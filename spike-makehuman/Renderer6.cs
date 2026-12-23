using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round-6 fragment material. Renderer4's rasteriser and PBR plumbing
/// (roughness map, dual-lobe GGX, micro normal, gradient environment),
/// with the SSS model replaced by a switchable one:
///
///   Sss = Off    — plain Lambert + GGX (the control);
///   Sss = Wrap4  — round 4's empirical wrap + travelled tint, copied
///                  verbatim (the middle column of the SSS comparison);
///   Sss = PreInt — pre-integrated skin shading (Penner 2010): the key
///                  diffuse term is SkinProfile's LUT of the measured
///                  six-Gaussian diffusion profile convolved over a
///                  sphere, indexed by N·L and the per-vertex radius of
///                  curvature (VertexScalar2, mm), with the radius
///                  scaled per channel by the diffusion-length ratio
///                  from the SkinOptics bake (DeltaTex) so the SAME
///                  melanin/haemoglobin parameters drive albedo and
///                  profile width.
///
/// Specular calibration (round 5, task 3) is parameterised: lobe
/// weights and the environment-specular scale are material fields, so
/// the before/after pair is the same code with different constants.
/// ComputedMaps marks materials whose roughness texture already
/// contains the facial-region factor (SkinOptics bake) so the renderer
/// does not apply RegionRoughness twice.
/// </summary>
public sealed record FragMat6(
    PngTexture? Tex,
    (double R, double G, double B) Flat,
    double Roughness = 0.5,
    double F0 = 0.04,
    double Wrap = 0.0,
    double Transmission = 0.0,
    (double R, double G, double B) SssColour = default,
    PngTexture? NormalTex = null,
    double NormalStrength = 0.0,
    PngTexture? RoughnessTex = null,
    PngTexture? MicroNormalTex = null,
    double MicroTile = 7.0,
    bool SkinPbr = false,
    double EnvIntensity = 1.0,
    bool TexRaw = false,
    bool UseFlatWithTex = false,
    bool Detail = false,
    bool DoubleSided = false,
    AlphaMode Alpha = AlphaMode.Opaque,
    double AlphaCutoff = 0.45,
    bool HairShading = false,
    SssMode Sss = SssMode.Wrap4,
    SkinProfile? Profile = null,
    PngTexture? DeltaTex = null,
    bool ComputedMaps = false,
    double SpecBroadW = 0.60,
    double SpecTightW = 0.55,
    double EnvSpecScale = 0.55,
    // Round 6, task 5: tileable detail layer (second, denser UV set).
    PngTexture? DetailNormalTex = null,
    PngTexture? DetailRoughTex = null,
    PngTexture? DetailAlbedoTex = null,
    double DetailTile = 26.0,
    double DetailStrength = 1.0,
    // Round 9, task 4: mid-frequency detail band (0.5–3 mm), sampled on
    // the same wrapped second UV set, weighted per anatomical region.
    PngTexture? MidNormalTex = null,
    PngTexture? MidRoughTex = null,
    PngTexture? MidAlbedoTex = null,
    double MidStrength = 0.0);

/// <summary>Round-6 renderer: Renderer3's rasteriser (same camera model,
/// same key/fill/back directions so rounds stay comparable) with the
/// round-4 material model, plus an optional look-at target override for
/// close-up framing (eyes / material crops).</summary>
public static class Renderer6
{
    public static (double X, double Y, double Z) CameraEye(HeadFrame frame, double azimuthDeg, double frameHeight,
        (double X, double Y, double Z)? target = null)
    {
        double az = azimuthDeg * Math.PI / 180.0;
        double dist = frameHeight * 1.9;
        var c = target ?? frame.Centre;
        return (c.X + Math.Sin(az) * dist, c.Y + frameHeight * 0.06, c.Z + Math.Cos(az) * dist);
    }

    public static RgbaImage Render(
        IReadOnlyList<(RenderMesh Mesh, Func<string, FragMat6> Mat)> layers,
        HeadFrame frame, DetailParams detail,
        double azimuthDeg, int width, int height, double frameHeight = 2.9,
        (double X, double Y, double Z)? backLight = null,
        (double X, double Y, double Z)? target = null,
        (double X, double Y, double Z)? keyLight = null)
    {
        int ss = 2;
        int W = width * ss, H = height * ss;
        var img = new float[W * H * 3];
        var depth = new double[W * H];
        Array.Fill(depth, double.PositiveInfinity);
        for (int i = 0; i < W * H; i++) { img[i * 3] = 0.16f; img[i * 3 + 1] = 0.17f; img[i * 3 + 2] = 0.19f; }

        var centre = target ?? frame.Centre;
        var eye = CameraEye(frame, azimuthDeg, frameHeight, target);
        var fwd = Norm(Sub(centre, eye));
        var right = Norm(Cross(fwd, (0, 1, 0)));
        var up = Cross(right, fwd);
        double dist = frameHeight * 1.9;
        double fovTan = (frameHeight * 0.5) / dist;
        var key = keyLight is null ? Norm((0.45, 0.75, 0.85)) : Norm(keyLight.Value);
        var fill = Norm((-0.6, 0.15, 0.45));
        var back = backLight is null ? Norm((-0.35, 0.45, -0.82)) : Norm(backLight.Value);

        foreach (int pass in new[] { 1, 2 })
        foreach (var (mesh, matFor) in layers)
        {
            var pos = mesh.Positions;
            var tris = new List<(int A, int B, int C, string G)>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                int a = mesh.Quads[q * 4], b = mesh.Quads[q * 4 + 1], c = mesh.Quads[q * 4 + 2], d = mesh.Quads[q * 4 + 3];
                tris.Add((a, b, c, mesh.Groups[q])); tris.Add((a, c, d, mesh.Groups[q]));
            }
            // Round 9: a mesh may carry precomputed smooth normals
            // (SeamSplit computes them on the unsplit topology so
            // UV-seam duplicates shade identically); otherwise
            // accumulate face normals per vertex as before.
            var normals = new double[mesh.VertexCount * 3];
            if (mesh.Normals is not null)
            {
                for (int i = 0; i < normals.Length; i++) normals[i] = mesh.Normals[i];
            }
            else
            {
                foreach (var (a, b, c, _) in tris)
                {
                    var ab = Sub(P(pos, b), P(pos, a)); var ac = Sub(P(pos, c), P(pos, a)); var n = Cross(ab, ac);
                    foreach (int v in new[] { a, b, c }) { normals[v * 3] += n.X; normals[v * 3 + 1] += n.Y; normals[v * 3 + 2] += n.Z; }
                }
                for (int v = 0; v < mesh.VertexCount; v++)
                {
                    double len = Math.Sqrt(normals[v * 3] * normals[v * 3] + normals[v * 3 + 1] * normals[v * 3 + 1] + normals[v * 3 + 2] * normals[v * 3 + 2]);
                    if (len > 1e-12) { normals[v * 3] /= len; normals[v * 3 + 1] /= len; normals[v * 3 + 2] /= len; }
                }
            }

            (double X, double Y, double Z) P2(int v) => P(pos, v);
            foreach (var (a, b, c, g) in tris)
            {
                var mat = matFor(g);
                bool isBlend = mat.Alpha == AlphaMode.Blend;
                if ((pass == 1) == isBlend) continue;
                var pa = Project(P2(a)); var pb = Project(P2(b)); var pc = Project(P2(c));
                if (pa is null || pb is null || pc is null) continue;
                var (x0, y0, z0) = pa.Value; var (x1, y1, z1) = pb.Value; var (x2, y2, z2) = pc.Value;
                double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                if (!mat.DoubleSided && area >= 0) continue;
                if (area == 0) continue;
                bool backFace = area > 0;

                var va = P2(a); var vb = P2(b); var vc = P2(c);
                (double U, double V) ua = (mesh.Uvs[a * 2], mesh.Uvs[a * 2 + 1]);
                (double U, double V) ub = (mesh.Uvs[b * 2], mesh.Uvs[b * 2 + 1]);
                (double U, double V) uc = (mesh.Uvs[c * 2], mesh.Uvs[c * 2 + 1]);

                (double X, double Y, double Z) T = (0, 0, 0), B = (0, 0, 0);
                bool hasFrame = false;
                if ((mat.NormalTex is not null && mat.NormalStrength > 0) || mat.MicroNormalTex is not null || mat.DetailNormalTex is not null || mat.MidNormalTex is not null)
                {
                    double detS = area;
                    var dPdx = Mul(Sub(Mul(Sub(vb, va), y2 - y0), Mul(Sub(vc, va), y1 - y0)), 1 / detS);
                    var dPdy = Mul(Sub(Mul(Sub(vc, va), x1 - x0), Mul(Sub(vb, va), x2 - x0)), 1 / detS);
                    double dudx = ((ub.U - ua.U) * (y2 - y0) - (uc.U - ua.U) * (y1 - y0)) / detS;
                    double dvdx = ((ub.V - ua.V) * (y2 - y0) - (uc.V - ua.V) * (y1 - y0)) / detS;
                    double dudy = ((uc.U - ua.U) * (x1 - x0) - (ub.U - ua.U) * (x2 - x0)) / detS;
                    double dvdy = ((uc.V - ua.V) * (x1 - x0) - (ub.V - ua.V) * (x2 - x0)) / detS;
                    double detUv = dudx * dvdy - dudy * dvdx;
                    if (Math.Abs(detUv) > 1e-10)
                    {
                        T = Mul(Sub(Mul(dPdx, dvdy), Mul(dPdy, dvdx)), 1 / detUv);
                        B = Mul(Sub(Mul(dPdy, dudx), Mul(dPdx, dudy)), 1 / detUv);
                        hasFrame = true;
                    }
                }

                int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
                int maxX = Math.Min(W - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
                int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
                int maxY = Math.Min(H - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
                for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    double w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) / area;
                    double w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) / area;
                    double w2 = 1 - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                    double z = w0 * z0 + w1 * z1 + w2 * z2;
                    int px = y * W + x;
                    if (z >= depth[px]) continue;

                    double u = w0 * ua.U + w1 * ub.U + w2 * uc.U;
                    double v = w0 * ua.V + w1 * ub.V + w2 * uc.V;
                    var wp = (X: w0 * va.X + w1 * vb.X + w2 * vc.X,
                              Y: w0 * va.Y + w1 * vb.Y + w2 * vc.Y,
                              Z: w0 * va.Z + w1 * vb.Z + w2 * vc.Z);
                    var nrm = Norm((w0 * normals[a * 3] + w1 * normals[b * 3] + w2 * normals[c * 3],
                                    w0 * normals[a * 3 + 1] + w1 * normals[b * 3 + 1] + w2 * normals[c * 3 + 1],
                                    w0 * normals[a * 3 + 2] + w1 * normals[b * 3 + 2] + w2 * normals[c * 3 + 2]));
                    if (mat.DoubleSided && backFace) nrm = Mul(nrm, -1);

                    double alpha = 1.0;
                    (double R, double G, double B) texRgb = (1, 1, 1);
                    bool hasTex = mat.Tex is not null;
                    if (hasTex)
                    {
                        var s = mat.TexRaw ? mat.Tex!.SampleRaw(u, v) : mat.Tex!.SampleLinear(u, v);
                        texRgb = (s.R, s.G, s.B); alpha = s.A;
                    }
                    if (mesh.VertexAlpha is not null)
                        alpha *= w0 * mesh.VertexAlpha[a] + w1 * mesh.VertexAlpha[b] + w2 * mesh.VertexAlpha[c];
                    if (mat.Alpha == AlphaMode.Cutout && alpha < mat.AlphaCutoff) continue;

                    (double R, double G, double B) albedo;
                    if (hasTex && mat.UseFlatWithTex) albedo = (mat.Flat.R * texRgb.R, mat.Flat.G * texRgb.G, mat.Flat.B * texRgb.B);
                    else if (hasTex) albedo = texRgb; else albedo = mat.Flat;
                    if (mesh.VertexTint is not null)
                    {
                        double tr = w0 * mesh.VertexTint[a * 3] + w1 * mesh.VertexTint[b * 3] + w2 * mesh.VertexTint[c * 3];
                        double tg = w0 * mesh.VertexTint[a * 3 + 1] + w1 * mesh.VertexTint[b * 3 + 1] + w2 * mesh.VertexTint[c * 3 + 1];
                        double tb = w0 * mesh.VertexTint[a * 3 + 2] + w1 * mesh.VertexTint[b * 3 + 2] + w2 * mesh.VertexTint[c * 3 + 2];
                        albedo = (albedo.R * tr, albedo.G * tg, albedo.B * tb);
                    }
                    if (mat.Detail) albedo = SkinDetail.Apply(albedo, wp, frame, detail);

                    // Round 6, task 5: tileable detail layer. Masked to the
                    // head/neck in world space (fades down the neck and
                    // outside the head volume) so atlas island borders and
                    // the neck seam never show a hard detail edge. Sampled
                    // on the wrapped second UV set (base UV x DetailTile).
                    double dMask = 0;
                    (double X, double Y, double Z) detailNt = (0, 0, 1);
                    bool haveDetailN = false;
                    double dRoughMul = 1.0;
                    if (mat.DetailNormalTex is not null || mat.DetailRoughTex is not null || mat.DetailAlbedoTex is not null
                        || mat.MidNormalTex is not null || mat.MidRoughTex is not null || mat.MidAlbedoTex is not null)
                    {
                        double dcx = wp.X - frame.Centre.X, dcy = wp.Y - frame.Centre.Y, dcz = wp.Z - frame.Centre.Z;
                        double dcen = Math.Sqrt(dcx * dcx + dcy * dcy + dcz * dcz);
                        double mHead = Math.Clamp((frame.Radius * 1.55 - dcen) / (frame.Radius * 0.45), 0, 1);
                        double mNeck = Math.Clamp((wp.Y - (frame.Chin.Y - 0.95)) / 0.85, 0, 1);
                        dMask = mHead * mNeck * mat.DetailStrength;
                        if (dMask > 0.003 || mat.MidStrength > 0)
                        {
                            double du = u * mat.DetailTile, dv = v * mat.DetailTile;
                            du -= Math.Floor(du); dv -= Math.Floor(dv);
                            if (dMask > 0.003)
                            {
                                if (mat.DetailAlbedoTex is not null)
                                {
                                    var da = mat.DetailAlbedoTex.SampleRaw(du, dv);
                                    double mul = 0.90 + 0.20 * da.R;
                                    mul = 1 + (mul - 1) * dMask;
                                    albedo = (albedo.R * mul, albedo.G * mul, albedo.B * mul);
                                }
                                if (mat.DetailRoughTex is not null)
                                {
                                    var dr = mat.DetailRoughTex.SampleRaw(du, dv);
                                    dRoughMul = 1 + ((0.82 + 0.36 * dr.R) - 1) * dMask;
                                }
                                if (mat.DetailNormalTex is not null)
                                {
                                    var dn = mat.DetailNormalTex.SampleRaw(du, dv);
                                    detailNt = ((dn.R * 2 - 1) * dMask, (dn.G * 2 - 1) * dMask, Math.Max(0.05, dn.B * 2 - 1));
                                    haveDetailN = true;
                                }
                            }
                            // Round 9 mid band: same wrapped UV set, but
                            // the weight is anatomical (nose wings >
                            // cheeks > forehead > chin), not global.
                            double wMid = mHead * mNeck * mat.MidStrength * MidRegionWeight(wp, frame);
                            if (wMid > 0.003)
                            {
                                if (mat.MidAlbedoTex is not null)
                                {
                                    var ma = mat.MidAlbedoTex.SampleRaw(du, dv);
                                    double mul = 1 + (ma.R - 0.5) * 0.55 * wMid;
                                    albedo = (albedo.R * mul, albedo.G * mul, albedo.B * mul);
                                }
                                if (mat.MidRoughTex is not null)
                                {
                                    var mr = mat.MidRoughTex.SampleRaw(du, dv);
                                    dRoughMul *= 1 + (mr.R - 0.5) * 0.55 * wMid;
                                }
                                if (mat.MidNormalTex is not null)
                                {
                                    var mn = mat.MidNormalTex.SampleRaw(du, dv);
                                    (double X, double Y, double Z) mnt =
                                        ((mn.R * 2 - 1) * wMid, (mn.G * 2 - 1) * wMid, Math.Max(0.05, mn.B * 2 - 1));
                                    detailNt = haveDetailN
                                        ? (detailNt.X + mnt.X, detailNt.Y + mnt.Y, detailNt.Z * mnt.Z)
                                        : mnt;
                                    haveDetailN = true;
                                }
                            }
                        }
                    }

                    var V = Norm(Sub(eye, wp));
                    (double R, double G, double B) col;
                    if (mat.HairShading)
                    {
                        var tan = (0.0, 1.0, 0.0);
                        if (mesh.VertexDir is not null)
                            tan = Norm((w0 * mesh.VertexDir[a * 3] + w1 * mesh.VertexDir[b * 3] + w2 * mesh.VertexDir[c * 3],
                                        w0 * mesh.VertexDir[a * 3 + 1] + w1 * mesh.VertexDir[b * 3 + 1] + w2 * mesh.VertexDir[c * 3 + 1],
                                        w0 * mesh.VertexDir[a * 3 + 2] + w1 * mesh.VertexDir[b * 3 + 2] + w2 * mesh.VertexDir[c * 3 + 2]));
                        col = ShadeHair(albedo, tan, V, key, fill);
                    }
                    else
                    {
                        var N = nrm;
                        double microStr = mat.SkinPbr ? SkinMaps.RegionMicro(wp, frame) : 0.0;
                        if (hasFrame && (mat.NormalTex is not null || mat.MicroNormalTex is not null))
                        {
                            (double X, double Y, double Z) nt = (0, 0, 1);
                            bool haveNt = false;
                            if (mat.NormalTex is not null && mat.NormalStrength > 0)
                            {
                                var ns = mat.NormalTex.SampleRaw(u, v);
                                nt = ((ns.R * 2 - 1) * mat.NormalStrength, (ns.G * 2 - 1) * mat.NormalStrength, ns.B * 2 - 1);
                                haveNt = true;
                            }
                            if (mat.MicroNormalTex is not null && microStr > 0.01)
                            {
                                var ms = mat.MicroNormalTex.SampleRaw(u * mat.MicroTile, v * mat.MicroTile);
                                (double X, double Y, double Z) mt = ((ms.R * 2 - 1) * microStr, (ms.G * 2 - 1) * microStr, Math.Max(0.05, ms.B * 2 - 1));
                                nt = haveNt
                                    ? Norm((nt.X + mt.X, nt.Y + mt.Y, nt.Z * mt.Z))
                                    : (mt.X, mt.Y, mt.Z);
                                haveNt = true;
                            }
                            if (haveDetailN)
                            {
                                // UDN blend: detail normal into the macro/micro
                                // tangent normal before the frame transform.
                                nt = haveNt
                                    ? Norm((nt.X + detailNt.X, nt.Y + detailNt.Y, nt.Z * detailNt.Z))
                                    : detailNt;
                                haveNt = true;
                            }
                            if (haveNt)
                            {
                                var tO = Norm(Sub(T, Mul(N, Dot(T, N))));
                                var bO = Norm(Sub(B, Mul(N, Dot(B, N))));
                                N = Norm((tO.X * nt.X + bO.X * nt.Y + N.X * nt.Z,
                                          tO.Y * nt.X + bO.Y * nt.Y + N.Y * nt.Z,
                                          tO.Z * nt.X + bO.Z * nt.Y + N.Z * nt.Z));
                            }
                        }
                        else if (haveDetailN && hasFrame)
                        {
                            var tO = Norm(Sub(T, Mul(N, Dot(T, N))));
                            var bO = Norm(Sub(B, Mul(N, Dot(B, N))));
                            N = Norm((tO.X * detailNt.X + bO.X * detailNt.Y + N.X * detailNt.Z,
                                      tO.Y * detailNt.X + bO.Y * detailNt.Y + N.Y * detailNt.Z,
                                      tO.Z * detailNt.X + bO.Z * detailNt.Y + N.Z * detailNt.Z));
                        }
                        double thick = 0;
                        if (mesh.VertexScalar is not null)
                            thick = w0 * mesh.VertexScalar[a] + w1 * mesh.VertexScalar[b] + w2 * mesh.VertexScalar[c];
                        double curvR = 0;
                        if (mesh.VertexScalar2 is not null)
                            curvR = w0 * mesh.VertexScalar2[a] + w1 * mesh.VertexScalar2[b] + w2 * mesh.VertexScalar2[c];
                        (double R, double G, double B) deltaRatio = (1, 1, 1);
                        if (mat.DeltaTex is not null)
                        {
                            var ds = mat.DeltaTex.SampleRaw(u, v);
                            deltaRatio = (Math.Max(0.05, ds.R * 2), Math.Max(0.05, ds.G * 2), Math.Max(0.05, ds.B * 2));
                        }
                        double rough = mat.Roughness;
                        if (mat.RoughnessTex is not null)
                            rough = mat.RoughnessTex.SampleRaw(u, v).R;
                        if (mat.SkinPbr && !mat.ComputedMaps)
                            rough = Math.Clamp(rough * SkinMaps.RegionRoughness(wp, frame), 0.08, 0.95);
                        else if (mat.SkinPbr)
                            rough = Math.Clamp(rough, 0.08, 0.95);
                        if (dRoughMul != 1.0) rough = Math.Clamp(rough * dRoughMul, 0.08, 0.95);
                        col = ShadeSurface(mat, albedo, N, V, key, fill, back, thick, curvR, deltaRatio, rough);
                    }

                    if (isBlend)
                    {
                        img[px * 3] = (float)(col.R * alpha + img[px * 3] * (1 - alpha));
                        img[px * 3 + 1] = (float)(col.G * alpha + img[px * 3 + 1] * (1 - alpha));
                        img[px * 3 + 2] = (float)(col.B * alpha + img[px * 3 + 2] * (1 - alpha));
                    }
                    else
                    {
                        depth[px] = z;
                        img[px * 3] = (float)Math.Min(1, col.R);
                        img[px * 3 + 1] = (float)Math.Min(1, col.G);
                        img[px * 3 + 2] = (float)Math.Min(1, col.B);
                    }
                }
            }

            (double X, double Y, double Z)? Project((double X, double Y, double Z) p)
            {
                var rel = Sub(p, eye);
                double cx = Dot(rel, right), cy = Dot(rel, up), cz = Dot(rel, fwd);
                if (cz <= 0.05) return null;
                double sx = (0.5 + (cx / cz) / fovTan * 0.5 * (H / (double)W)) * W;
                double sy = (0.5 - (cy / cz) / fovTan * 0.5) * H;
                return (sx, sy, cz);
            }
        }

        var outImg = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double r = 0, g = 0, b = 0;
            for (int dy = 0; dy < ss; dy++)
            for (int dx = 0; dx < ss; dx++)
            {
                int i = ((y * ss + dy) * W + (x * ss + dx)) * 3;
                r += img[i]; g += img[i + 1]; b += img[i + 2];
            }
            outImg.SetPixel(x, y, Gamma(r / 4), Gamma(g / 4), Gamma(b / 4));
        }
        return outImg;
    }

    /// <summary>Procedural gradient environment: sky zenith, warm horizon,
    /// dark ground, plus a soft sun blob around the key-light direction.
    /// Input direction need not be normalised.</summary>
    private static (double R, double G, double B) EnvColour((double X, double Y, double Z) d)
    {
        var n = Norm(d);
        (double R, double G, double B) sky = (0.42, 0.52, 0.68), hor = (0.78, 0.72, 0.64), gnd = (0.26, 0.22, 0.19);
        (double R, double G, double B) c;
        if (n.Y >= 0)
        {
            double t = Math.Pow(n.Y, 0.6);
            c = (hor.R + (sky.R - hor.R) * t, hor.G + (sky.G - hor.G) * t, hor.B + (sky.B - hor.B) * t);
        }
        else
        {
            double t = Math.Pow(-n.Y, 0.5);
            c = (hor.R + (gnd.R - hor.R) * t, hor.G + (gnd.G - hor.G) * t, hor.B + (gnd.B - hor.B) * t);
        }
        var keyDir = Norm((0.45, 0.75, 0.85));
        double sun = Math.Pow(Math.Max(0, Dot(n, keyDir)), 24.0);
        return (c.R + sun * 0.50, c.G + sun * 0.46, c.B + sun * 0.36);
    }

    private static (double R, double G, double B) ShadeSurface(
        FragMat6 mat, (double R, double G, double B) albedo,
        (double X, double Y, double Z) N, (double X, double Y, double Z) V,
        (double X, double Y, double Z) key, (double X, double Y, double Z) fill,
        (double X, double Y, double Z) back, double thick, double curvR,
        (double R, double G, double B) deltaRatio, double rough)
    {
        double ndv = Math.Max(0.0, Dot(N, V));

        // --- Environment diffuse (same as round 4). ---
        var envAmb = EnvColour(N);
        double amb = 0.38 * mat.EnvIntensity;
        double r = albedo.R * envAmb.R * amb;
        double g = albedo.G * envAmb.G * amb;
        double b = albedo.B * envAmb.B * amb;

        // --- Key light diffuse: three switchable SSS models. ---
        double ndlRaw = Dot(N, key);
        double ndl = Math.Max(0, ndlRaw);
        (double R, double G, double B) diffK;
        double travelled = 0; // round-4 term only
        switch (mat.Sss)
        {
            case SssMode.PreInt when mat.Profile is not null && curvR > 0:
            {
                // Pre-integrated skin shading: LUT of the measured
                // diffusion profile convolved over a sphere. Radius is
                // scaled per channel by the diffusion-length ratio from
                // the optics bake (r_eff = r / (δ_local/δ_mean)): the
                // dimensionless group is δ/r, so a locally shorter δ
                // (bloodier skin, G/B channels) behaves like a larger
                // radius — less wrap in that channel.
                var lut = mat.Profile.Sample(ndlRaw,
                    curvR / deltaRatio.R, curvR / deltaRatio.G, curvR / deltaRatio.B);
                diffK = lut;
                break;
            }
            case SssMode.Wrap4 when mat.Wrap > 0:
            {
                // Round 4's empirical model, verbatim: smoothstep wrap
                // profile + travelled fraction tinted and attenuated by
                // exp(−thickness·2.2).
                double prof = Math.Clamp((ndlRaw + mat.Wrap) / (1 + mat.Wrap), 0, 1);
                prof = prof * prof * (3 - 2 * prof);
                diffK = (prof, prof, prof);
                travelled = Math.Max(0, prof - ndl);
                break;
            }
            default:
                diffK = (ndl, ndl, ndl);
                break;
        }
        var specK = DualLobeSpec(mat, N, V, key, ndv, ndl, rough);
        r += albedo.R * diffK.R + specK.R;
        g += albedo.G * diffK.G + specK.G;
        b += albedo.B * diffK.B + specK.B;

        // Round-4 travelled tint (Wrap4 mode only; in PreInt mode the
        // red shift is inside the LUT, in Off mode there is none).
        if (mat.Sss == SssMode.Wrap4 && travelled > 0 && thick > 0)
        {
            double att = Math.Exp(-thick * 2.2);
            double s = travelled * att * 0.55;
            r += mat.SssColour.R * s * (0.35 + 0.65 * albedo.R);
            g += mat.SssColour.G * s * (0.35 + 0.65 * albedo.G);
            b += mat.SssColour.B * s * (0.35 + 0.65 * albedo.B);
        }

        // --- Fill: diffuse only, 0.35, wrapped like round 4. ---
        double ndlF = Math.Max(0, Dot(N, fill));
        double wrapF = mat.Wrap > 0 && mat.Sss != SssMode.Off
            ? Math.Clamp((Dot(N, fill) + mat.Wrap) / (1 + mat.Wrap), 0, 1) : ndlF;
        r += albedo.R * 0.35 * wrapF;
        g += albedo.G * 0.35 * wrapF;
        b += albedo.B * 0.35 * wrapF;

        // --- Environment specular (scale is a calibration field). ---
        if (mat.EnvIntensity > 0)
        {
            var R = Norm((2 * ndv * N.X - V.X, 2 * ndv * N.Y - V.Y, 2 * ndv * N.Z - V.Z));
            var envR = EnvColour(R);
            (double R, double G, double B) envMean = (0.55, 0.53, 0.50);
            double blur = Math.Clamp(rough, 0, 1);
            var envSpec = (R: envR.R + (envMean.R - envR.R) * blur,
                           G: envR.G + (envMean.G - envR.G) * blur,
                           B: envR.B + (envMean.B - envR.B) * blur);
            double fEnv = mat.F0 + (1 - mat.F0) * Math.Pow(1 - ndv, 5);
            double es = fEnv * mat.EnvIntensity * mat.EnvSpecScale;
            r += envSpec.R * es; g += envSpec.G * es; b += envSpec.B * es;
        }

        // --- SSS transmission (round 3, kept; off in the Off control). ---
        if (mat.Sss != SssMode.Off && mat.Transmission > 0 && thick > 0)
        {
            var ld = Norm((back.X + N.X * 0.35, back.Y + N.Y * 0.35, back.Z + N.Z * 0.35));
            double vdl = Math.Clamp(Dot(V, Mul(ld, -1)), 0, 1);
            double trans = Math.Pow(vdl, 3.0) * mat.Transmission * Math.Exp(-thick * 3.2);
            r += mat.SssColour.R * trans;
            g += mat.SssColour.G * trans;
            b += mat.SssColour.B * trans;
        }
        return (r, g, b);
    }

    /// <summary>Dual-lobe GGX with calibration weights from the
    /// material (round 4: 0.60 broad / 0.55 tight; round 5 calibration:
    /// 0.32 / 0.38 — see NOTES round 5, task 3).</summary>
    private static (double R, double G, double B) DualLobeSpec(
        FragMat6 mat, (double X, double Y, double Z) N, (double X, double Y, double Z) V,
        (double X, double Y, double Z) L, double ndv, double ndl, double rough)
    {
        if (ndl <= 0) return (0, 0, 0);
        double sBroad = Ggx(N, V, L, ndv, ndl, Math.Clamp(rough * 1.5, 0.05, 1.0), mat.F0);
        double sTight = Ggx(N, V, L, ndv, ndl, Math.Clamp(rough * 0.55, 0.05, 1.0), mat.F0);
        double s = mat.SpecBroadW * sBroad + mat.SpecTightW * sTight;
        return (s, s, s);
    }

    private static double Ggx(
        (double X, double Y, double Z) N, (double X, double Y, double Z) V,
        (double X, double Y, double Z) L, double ndv, double ndl, double rough, double f0)
    {
        var H = Norm((L.X + V.X, L.Y + V.Y, L.Z + V.Z));
        double ndh = Math.Max(0, Dot(N, H));
        double vdh = Math.Max(0, Dot(V, H));
        double a = rough * rough;
        double a2 = a * a;
        double denom = ndh * ndh * (a2 - 1) + 1;
        double D = a2 / (Math.PI * denom * denom);
        double k = (rough + 1) * (rough + 1) / 8;
        double G = (ndl / (ndl * (1 - k) + k)) * (Math.Max(ndv, 1e-4) / (Math.Max(ndv, 1e-4) * (1 - k) + k));
        double F = f0 + (1 - f0) * Math.Pow(1 - vdh, 5);
        return D * G * F / (4 * Math.Max(ndv, 1e-4) * ndl + 1e-6) * ndl;
    }

    /// <summary>Kajiya-Kay hair shading (same as Renderer3).</summary>
    private static (double R, double G, double B) ShadeHair(
        (double R, double G, double B) albedo, (double X, double Y, double Z) T,
        (double X, double Y, double Z) V,
        (double X, double Y, double Z) key, (double X, double Y, double Z) fill)
    {
        double SinBetween((double X, double Y, double Z) t, (double X, double Y, double Z) d)
        {
            double c = Math.Clamp(Dot(t, d), -1, 1);
            return Math.Sqrt(Math.Max(0, 1 - c * c));
        }
        double diffK = SinBetween(T, key);
        double diffF = SinBetween(T, fill);
        var H = Norm((key.X + V.X, key.Y + V.Y, key.Z + V.Z));
        double specTint = Math.Clamp(0.35 + 2.2 * albedo.G, 0, 1);
        double spec = Math.Pow(SinBetween(T, H), 110) * 0.32 * (0.25 + 0.75 * diffK) * specTint;
        double shade = 0.30 + 0.85 * diffK + 0.30 * diffF;
        return (albedo.R * shade + spec, albedo.G * shade + spec, albedo.B * shade + spec);
    }

    /// <summary>Round 9: anatomical weight for the mid-frequency detail
    /// band. Nose wings carry the strongest mid structure (pore size
    /// and sebaceous variation peak there), cheeks medium, forehead
    /// lighter and smoother, chin/jaw weakest. Smooth falloffs only —
    /// no hard region borders. Returns 0..1 before the caller's
    /// strength and head/neck masks are applied.</summary>
    private static double MidRegionWeight((double X, double Y, double Z) wp, HeadFrame f)
    {
        double D((double X, double Y, double Z) a) =>
            Math.Sqrt((wp.X - a.X) * (wp.X - a.X) + (wp.Y - a.Y) * (wp.Y - a.Y) + (wp.Z - a.Z) * (wp.Z - a.Z));
        double Fall(double d, double r)
        {
            double t = Math.Clamp(1 - d / r, 0, 1);
            return t * t * (3 - 2 * t);
        }
        double w = 0.30;
        // Forehead band: above the brows, front of the head.
        double fhBand = Math.Clamp((wp.Y - (f.EyeY + 0.18)) / 0.30, 0, 1)
                      * Math.Clamp(((f.EyeY + 1.10) - wp.Y) / 0.30, 0, 1)
                      * Math.Clamp((wp.Z - (f.Centre.Z - 0.15)) / 0.30, 0, 1);
        w = Math.Max(w, 0.55 * fhBand);
        // Cheek apples.
        double cheek = Math.Min(
            D((f.Centre.X - 0.46, f.EyeY - 0.27, f.Centre.Z + 0.44)),
            D((f.Centre.X + 0.46, f.EyeY - 0.27, f.Centre.Z + 0.44)));
        w = Math.Max(w, 0.85 * Fall(cheek, 0.58));
        // Nose + wings: the strongest mid band on the face.
        w = Math.Max(w, 0.80 * Fall(D(f.NoseTip), 0.50));
        // Chin/jaw: weakest.
        if (wp.Y < f.Mouth.Y - 0.05) w = Math.Min(w, 0.35);
        return w;
    }

    private static byte Gamma(double linear) => (byte)Math.Clamp(Math.Pow(Math.Max(0, linear), 1 / 2.2) * 255, 0, 255);
    private static (double X, double Y, double Z) P(float[] pos, int v) => (pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]);
    private static (double X, double Y, double Z) Sub((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static (double X, double Y, double Z) Mul((double X, double Y, double Z) a, double s) => (a.X * s, a.Y * s, a.Z * s);
    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static (double X, double Y, double Z) Norm((double X, double Y, double Z) a)
    {
        double l = Math.Sqrt(Dot(a, a));
        return l < 1e-12 ? a : (a.X / l, a.Y / l, a.Z / l);
    }
}
