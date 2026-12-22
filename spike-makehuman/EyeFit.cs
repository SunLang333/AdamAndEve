namespace MhSpike;

/// <summary>
/// Round 6, task 1 — eyeball fit, measured before it is fitted.
///
/// Rounds 2–5 fitted the CC0 low-poly eye proxy the way Round2.cs
/// describes: uniform scale from the ratio of the two meshes'
/// inter-centroid distances, then a translation that aligns the
/// combined centre. That keys the scale to the distance between the
/// two side centroids of the proxy — a number that is not the proxy's
/// diameter — and never looks at the lid aperture at all. This file
/// measures the actual geometry (helper-eyeball sphere the body was
/// authored around, the lid aperture ring, the proxy's own iris as
/// painted in its texture) and then fits against anatomy:
///
///   eyeball Ø ≈ 24 mm, iris Ø ≈ 11.7 mm (iris/eyeball ≈ 0.49),
///   palpebral fissure ≈ 29 mm wide × ≈ 10 mm high, so the lids clip
///   the iris top and bottom. The head's own scale factor is taken
///   from its measured fissure width against 29 mm, so the anatomy
///   ratios land on THIS head rather than on a nominal one.
///
/// The fit itself: proxy scaled so its painted iris comes out at the
/// target diameter, centred on the aperture centroid in X/Y, seated in
/// Z so the corneal apex sits ~0.5 mm proud of the lid-margin plane.
/// Then the socket-zone body vertices are hugged onto the ball
/// (pushed out to R + 0.4 mm if the new ball would poke through or
/// swallow them), a corneal cap is generated at real corneal
/// proportions (sphere radius 0.65 R, limbus at the iris edge), and a
/// tear-meniscus ribbon is built along the lower lid margin.
/// </summary>
public static class EyeFit
{
    public sealed class Side
    {
        public required (double X, double Y, double Z) Centre;   // fitted eyeball centre (dm)
        public required double Radius;                            // fitted eyeball mean radius (dm)
        public required double IrisDiamMm;
        public required RenderMesh Ball;
        public required RenderMesh Cornea;
        public required RenderMesh TearLine;
    }

    public sealed class Result
    {
        public required Side Left, Right;
        public required float[] Pos;      // neutral positions with the lid hug applied
        public required string Report;    // measured numbers, for NOTES / console
    }

    private sealed record ProxyInfo((double X, double Y, double Z) Centre, double Radius, double IrisDiam, double Front, (double U, double V) IrisUv);

    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);
    private static double Dist((double X, double Y, double Z) a, (double X, double Y, double Z) b)
    { double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z; return Math.Sqrt(dx * dx + dy * dy + dz * dz); }

    /// <summary>Vertex → OBJ group of the first quad that uses it.</summary>
    public static string[] VertexGroups(MhMesh mesh)
    {
        var g = new string[mesh.VertexCount];
        Array.Fill(g, "");
        for (int q = 0; q < mesh.QuadCount; q++)
            for (int k = 0; k < 4; k++)
            {
                int v = mesh.QuadIndices[q * 4 + k];
                if (g[v].Length == 0) g[v] = mesh.QuadGroups[q];
            }
        return g;
    }

    public static List<int> GroupVerts(MhMesh mesh, string group)
    {
        var set = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
            if (mesh.QuadGroups[q] == group)
                for (int k = 0; k < 4; k++) set.Add(mesh.QuadIndices[q * 4 + k]);
        return set.ToList();
    }

    public static (double X, double Y, double Z) Centroid(float[] pos, IEnumerable<int> verts)
    {
        double sx = 0, sy = 0, sz = 0; int n = 0;
        foreach (int v in verts) { sx += pos[v * 3]; sy += pos[v * 3 + 1]; sz += pos[v * 3 + 2]; n++; }
        return (sx / n, sy / n, sz / n);
    }

    public static Result Fit(MhMesh mesh, float[] neutral, HeadFrame frame, MhMesh proxy, string irisTexPath)
    {
        var report = new System.Text.StringBuilder();
        var vg = VertexGroups(mesh);

        // ---------- proxy self-measurement ----------
        // Side centres/radii in proxy-local units; iris verts identified by
        // their UV falling inside the iris disc of the eye texture
        // (measured on green_eye.png: centre (0.496, 0.500), Ø 0.635 of
        // the texture; brown/blue share the layout).
        var irisTex = PngTexture.Load(irisTexPath);
        var proxyInfo = new Dictionary<bool, ProxyInfo>();
        foreach (bool plus in new[] { true, false })
        {
            var sideVerts = new List<int>();
            for (int v = 0; v < proxy.VertexCount; v++)
                if ((proxy.Positions[v * 3] > 0) == plus) sideVerts.Add(v);
            var c = Centroid(proxy.Positions, sideVerts);
            double rMean = sideVerts.Average(v => Dist(V(proxy.Positions, v), c));
            double front = sideVerts.Max(v => proxy.Positions[v * 3 + 2]) - c.Z;
            // Iris verts identified by sampling the eye texture at each
            // vert's UV: the painted iris is saturated, the sclera is not.
            // (A UV-disc chord test was tried first and is wrong for this
            // proxy: it returned an "iris" larger than the ball itself.)
            var irisVerts = sideVerts.Where(v =>
            {
                var t = irisTex.SampleRaw(proxy.Uvs[v * 2], proxy.Uvs[v * 2 + 1]);
                double mx = Math.Max(t.R, Math.Max(t.G, t.B)), mn = Math.Min(t.R, Math.Min(t.G, t.B));
                return mx > 0.05 && (mx - mn) / Math.Max(mx, 1e-9) > 0.30;
            }).ToList();
            var ic = Centroid(proxy.Positions, irisVerts);
            var ax = (X: ic.X - c.X, Y: ic.Y - c.Y, Z: ic.Z - c.Z);
            double al = Math.Sqrt(ax.X * ax.X + ax.Y * ax.Y + ax.Z * ax.Z);
            ax = (ax.X / al, ax.Y / al, ax.Z / al);
            double irisRad = irisVerts.Average(v =>
            {
                var p = V(proxy.Positions, v);
                double dx = p.X - c.X, dy = p.Y - c.Y, dz = p.Z - c.Z;
                double along = dx * ax.X + dy * ax.Y + dz * ax.Z;
                return Math.Sqrt(Math.Max(0, dx * dx + dy * dy + dz * dz - along * along));
            });
            double iu = irisVerts.Average(v => (double)proxy.Uvs[v * 2]);
            double iv = irisVerts.Average(v => (double)proxy.Uvs[v * 2 + 1]);
            proxyInfo[plus] = new ProxyInfo(c, rMean, 2 * irisRad, front, (iu, iv));
            report.AppendLine($"proxy side {(plus ? "L(+x)" : "R(-x)")}: centre {c}, mean radius {rMean:F3} dm, " +
                              $"iris verts {irisVerts.Count}/{sideVerts.Count}, iris Ø {2 * irisRad:F3} dm (iris/ball {irisRad / rMean:F3}), front extent {front:F3} dm");
        }

        // ---------- per-side measurement + fit ----------
        var pos = (float[])neutral.Clone();
        Side FitSide(bool left)
        {
            string helperGroup = left ? "helper-l-eye" : "helper-r-eye";
            var helperVerts = GroupVerts(mesh, helperGroup);
            var hc = Centroid(neutral, helperVerts);
            double hRad = helperVerts.Average(v => Dist(V(neutral, v), hc));

            // Aperture: body verts hugging the helper ball in the front
            // hemisphere — the lid-margin outline. On this topology the
            // opening is a near-circular hole the helper ball plugs
            // (measured 30.5 x 29.7 mm); the almond read comes from the
            // lid folds and lashes, not from a narrow hole.
            var ring = new List<int>();
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                if (vg[v] != "body") continue;
                var p = V(neutral, v);
                double d = Dist(p, hc);
                if (Math.Abs(d - hRad) < 0.015 && p.Z > hc.Z + 0.02) ring.Add(v);
            }
            double apW = ring.Max(v => neutral[v * 3]) - ring.Min(v => neutral[v * 3]);
            double apH = ring.Max(v => neutral[v * 3 + 1]) - ring.Min(v => neutral[v * 3 + 1]);
            var apC = Centroid(neutral, ring);
            double ringZ = ring.Max(v => neutral[v * 3 + 2]);

            // Round-5 fit, replicated for the "before" numbers: scale from
            // inter-centroid distance, combined-centre alignment.
            double ipdMorph = Math.Abs(frame.EyeL.X - frame.EyeR.X);
            double ipdProxy = Math.Abs(proxyInfo[true].Centre.X - proxyInfo[false].Centre.X);
            double s5 = ipdMorph / ipdProxy;
            var info5 = proxyInfo[left];
            double ballDiam5 = 2 * info5.Radius * s5 * 100;
            double irisDiam5 = info5.IrisDiam * s5 * 100;
            var pc5 = ((proxyInfo[true].Centre.X + proxyInfo[false].Centre.X) / 2,
                       (proxyInfo[true].Centre.Y + proxyInfo[false].Centre.Y) / 2,
                       (proxyInfo[true].Centre.Z + proxyInfo[false].Centre.Z) / 2);
            var mc5 = ((frame.EyeL.X + frame.EyeR.X) / 2, (frame.EyeL.Y + frame.EyeR.Y) / 2, (frame.EyeL.Z + frame.EyeR.Z) / 2);
            var fittedC5 = (mc5.Item1 + (info5.Centre.X - pc5.Item1) * s5,
                            mc5.Item2 + (info5.Centre.Y - pc5.Item2) * s5,
                            mc5.Item3 + (info5.Centre.Z - pc5.Item3) * s5);
            double off5 = Dist(fittedC5, hc);

            // New fit. The socket is a Ø30 mm hole plugged by the helper
            // ball, so the fitted ball goes back to near-socket size
            // (Ø29 mm, 0.5 mm clearance) at the helper centre — a smaller
            // ball leaves a visible gap ring (round-6 first attempt:
            // Ø11.6 mm via the broken iris measure, unusable). The
            // painted iris is proportionally small on this proxy
            // (iris/ball 0.33 vs anatomical 0.49), so the iris size is
            // corrected by remapping the ball's UVs radially around the
            // iris centre instead of by scaling the ball.
            double headScale = (apW * 100) / 29.0;                    // fissure 29 mm ↔ this head
            double irisTargetDm = 0.117 * headScale;                  // iris Ø 11.7 mm, in dm
            var info = proxyInfo[left];
            double radius = hRad - 0.005;
            double s = radius / info.Radius;
            var centre = hc;
            double paintedIrisDm = info.IrisDiam * s;
            double uvK = irisTargetDm / paintedIrisDm;
            report.AppendLine($"{(left ? "left" : "right")} eye: helper centre {hc}, helper mean radius {hRad * 100:F1} mm; " +
                $"aperture {apW * 100:F1} x {apH * 100:F1} mm (w x h), margin front z {ringZ:F3} dm");
            report.AppendLine($"  round-5 fit: ball Ø {ballDiam5:F1} mm, iris Ø {irisDiam5:F1} mm, centre offset vs helper {off5 * 100:F1} mm");
            report.AppendLine($"  round-6 fit: head scale {headScale:F3}, ball Ø {2 * radius * 100:F1} mm at helper centre, " +
                $"painted iris Ø {paintedIrisDm * 100:F1} mm -> UV remap x{uvK:F2} -> {irisTargetDm * 100:F1} mm, " +
                $"apex {(centre.Z + radius - ringZ) * 100:F2} mm vs margin front plane");

            // Build the ball.
            var bp = new float[proxy.Positions.Length];
            for (int v = 0; v < proxy.VertexCount; v++)
            {
                if ((proxy.Positions[v * 3] > 0) != left) { bp[v * 3] = float.NaN; continue; }
                bp[v * 3] = (float)(centre.X + (proxy.Positions[v * 3] - info.Centre.X) * s);
                bp[v * 3 + 1] = (float)(centre.Y + (proxy.Positions[v * 3 + 1] - info.Centre.Y) * s);
                bp[v * 3 + 2] = (float)(centre.Z + (proxy.Positions[v * 3 + 2] - info.Centre.Z) * s);
            }
            // Keep only quads whose verts all belong to this side.
            var quads = new List<int>(); var groups = new List<string>();
            for (int q = 0; q < proxy.QuadCount; q++)
            {
                bool ok = true;
                for (int k = 0; k < 4; k++) if (float.IsNaN(bp[proxy.QuadIndices[q * 4 + k] * 3])) { ok = false; break; }
                if (!ok) continue;
                for (int k = 0; k < 4; k++) quads.Add(proxy.QuadIndices[q * 4 + k]);
                groups.Add("proxy-eye");
            }
            var buv = (float[])proxy.Uvs.Clone();
            for (int v = 0; v < proxy.VertexCount; v++)
            {
                if ((proxy.Positions[v * 3] > 0) != left) continue;
                buv[v * 2] = (float)(info.IrisUv.U + (proxy.Uvs[v * 2] - info.IrisUv.U) * uvK);
                buv[v * 2 + 1] = (float)(info.IrisUv.V + (proxy.Uvs[v * 2 + 1] - info.IrisUv.V) * uvK);
            }
            var ball = new RenderMesh { Positions = bp, Uvs = buv, Quads = quads.ToArray(), Groups = groups.ToArray() };

            // Lid hug: socket-zone body verts that fall inside the new ball
            // are pushed out to R + 0.4 mm along the ray from the centre.
            int hugged = 0;
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                if (vg[v] != "body") continue;
                var p = V(pos, v);
                if (Dist(p, hc) > 0.36) continue;
                double d = Dist(p, centre);
                if (d < radius + 0.004 && d > 1e-6 && p.Z > centre.Z - radius * 0.35)
                {
                    double k = (radius + 0.004) / d;
                    pos[v * 3] = (float)(centre.X + (p.X - centre.X) * k);
                    pos[v * 3 + 1] = (float)(centre.Y + (p.Y - centre.Y) * k);
                    pos[v * 3 + 2] = (float)(centre.Z + (p.Z - centre.Z) * k);
                    hugged++;
                }
            }
            report.AppendLine($"  lid hug: {hugged} body verts pushed onto the ball");

            // Cornea: spherical cap at real proportions.
            double rc = 0.65 * radius;
            double aC = irisTargetDm / 2 * 1.03;
            double rimZ = centre.Z + Math.Sqrt(Math.Max(1e-9, radius * radius - aC * aC));
            double zcc = rimZ - Math.Sqrt(Math.Max(1e-9, rc * rc - aC * aC));
            var cornea = BuildCap(centre, zcc, rc, aC, "cornea");

            // Tear line: ribbon along the lower lid margin (ring verts below
            // the centre, sorted by x), dropping 1.4 mm down-forward.
            var lower = ring.Where(v => neutral[v * 3 + 1] < centre.Y - 0.01
                                        && Math.Abs(neutral[v * 3] - centre.X) < apW * 0.30)
                            .OrderBy(v => neutral[v * 3]).ToList();
            var tear = BuildTearRibbon(pos, lower);
            report.AppendLine($"  cornea: Rc {rc * 100:F1} mm, apex {(zcc + rc - rimZ) * 100:F2} mm proud of sclera at limbus; tear ribbon {lower.Count} margin verts");

            return new Side { Centre = centre, Radius = radius, IrisDiamMm = irisTargetDm * 100, Ball = ball, Cornea = cornea, TearLine = tear };
        }

        var left = FitSide(true);
        var right = FitSide(false);
        return new Result { Left = left, Right = right, Pos = pos, Report = report.ToString() };
    }

    private static RenderMesh BuildCap((double X, double Y, double Z) centre, double zcc, double rc, double aC, string group)
    {
        int seg = 24, rings = 6;
        double maxAng = Math.Asin(Math.Min(1, aC / rc));
        var pos = new List<float>(); var uv = new List<float>(); var alpha = new List<float>();
        for (int j = 0; j <= rings; j++)
        {
            double ang = maxAng * j / rings;
            double rr = rc * Math.Sin(ang), zz = zcc + rc * Math.Cos(ang);
            for (int i = 0; i <= seg; i++)
            {
                double t = 2 * Math.PI * i / seg;
                pos.Add((float)(centre.X + rr * Math.Cos(t)));
                pos.Add((float)(centre.Y + rr * Math.Sin(t)));
                pos.Add((float)zz);
                uv.Add(0.5f); uv.Add(0.5f);
                alpha.Add((float)(0.34 - 0.20 * (j / (double)rings))); // apex 0.34 → rim 0.14
            }
        }
        var quads = new List<int>(); var groups = new List<string>();
        for (int j = 0; j < rings; j++)
            for (int i = 0; i < seg; i++)
            {
                int a = j * (seg + 1) + i, b = a + 1, c = a + seg + 1, d = c + 1;
                quads.Add(a); quads.Add(b); quads.Add(d); quads.Add(c);
                groups.Add(group);
            }
        return new RenderMesh
        {
            Positions = pos.ToArray(), Uvs = uv.ToArray(), Quads = quads.ToArray(),
            Groups = groups.ToArray(), VertexAlpha = alpha.ToArray(),
        };
    }

    private static RenderMesh BuildTearRibbon(float[] pos, List<int> margin)
    {
        var p = new List<float>(); var uv = new List<float>(); var alpha = new List<float>();
        foreach (int v in margin)
        {
            p.Add(pos[v * 3]); p.Add(pos[v * 3 + 1]); p.Add(pos[v * 3 + 2]);
            uv.Add(0.5f); uv.Add(0.5f); alpha.Add(0.38f);
            p.Add(pos[v * 3]); p.Add(pos[v * 3 + 1] - 0.008f); p.Add(pos[v * 3 + 2] + 0.002f);
            uv.Add(0.5f); uv.Add(0.5f); alpha.Add(0.0f);
        }
        var quads = new List<int>(); var groups = new List<string>();
        for (int i = 0; i + 1 < margin.Count; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            quads.Add(a); quads.Add(c); quads.Add(d); quads.Add(b);
            groups.Add("tearline");
        }
        return new RenderMesh
        {
            Positions = p.ToArray(), Uvs = uv.ToArray(), Quads = quads.ToArray(),
            Groups = groups.ToArray(), VertexAlpha = alpha.ToArray(),
        };
    }
}
