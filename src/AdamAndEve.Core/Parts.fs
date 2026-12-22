namespace AdamAndEve.Core

open System
open Scalar

/// Eyeballs, lashes, brows, ears, the mouth interior, hair and clothes.
///
/// Every part is built from the posed control cage rather than from its
/// own copy of where the face ought to be. The lash line runs along the
/// aperture ring, so a blink takes it along; the lower teeth hang off the
/// lower lip points, so an open jaw doesn't leave them floating. That
/// single decision is what keeps expressions honest without a second,
/// hand-maintained description of what each one does.
module Parts =

    let private v3 x y z : Vec3 = { X = x * 1.0<mm>; Y = y * 1.0<mm>; Z = z * 1.0<mm> }
    let private fx (q: Vec3) = float q.X
    let private fy (q: Vec3) = float q.Y
    let private fz (q: Vec3) = float q.Z
    let private add (q: Vec3) x y z = v3 (fx q + x) (fy q + y) (fz q + z)

    /// A small mesh builder: tubes, ellipsoids and grids into one part.
    type Builder(name: string, texture: string) =
        let verts = ResizeArray<Vec3>()
        let uvs = ResizeArray<float * float>()
        let colours = ResizeArray<float * float * float>()
        let idx = ResizeArray<int>()

        member _.AddVertex q uv colour =
            verts.Add q; uvs.Add uv; colours.Add colour
            verts.Count - 1

        member _.Tri a b c = idx.AddRange [| a; b; c |]
        member b.Quad a c d e = b.Tri a c d; b.Tri a d e

        member b.Grid (rows: int list list) (wrap: bool) =
            for r in 0 .. rows.Length - 2 do
                let n = rows.[r].Length
                let quads = if wrap then n else n - 1
                for c in 0 .. quads - 1 do
                    let c1 = (c + 1) % n
                    b.Quad rows.[r].[c] rows.[r].[c1] rows.[r + 1].[c1] rows.[r + 1].[c]

        /// A tapered tube along a curve, flattened against the head.
        /// Hair locks, brows, lashes and the ear's helix are all this:
        /// a designed clump with a point, not a ribbon and not strands.
        member b.Tube (curve: Vec3[]) (widths: float[]) (thicks: float[])
                      (colour: float -> float * float * float) =
            // Resample the control curve as a Catmull-Rom spline, so a
            // brow or a lock authored with six points doesn't render as
            // six straight sticks.
            let curve, widths, thicks =
                let sub = 3
                let at (arr: 'a[]) i = arr.[max 0 (min (arr.Length - 1) i)]
                let cr (a: float) b c d t =
                    0.5 * (2.0 * b + (-a + c) * t
                           + (2.0 * a - 5.0 * b + 4.0 * c - d) * t * t
                           + (-a + 3.0 * b - 3.0 * c + d) * t * t * t)
                let samples =
                    [| for i in 0 .. curve.Length - 2 do
                           for k in 0 .. sub - 1 do
                               let t = float k / float sub
                               let p j = at curve (i + j - 1)
                               yield (v3 (cr (fx (p 0)) (fx (p 1)) (fx (p 2)) (fx (p 3)) t)
                                         (cr (fy (p 0)) (fy (p 1)) (fy (p 2)) (fy (p 3)) t)
                                         (cr (fz (p 0)) (fz (p 1)) (fz (p 2)) (fz (p 3)) t),
                                      lerp widths.[i] widths.[i + 1] t,
                                      lerp thicks.[i] thicks.[i + 1] t)
                       yield (curve.[curve.Length - 1], widths.[widths.Length - 1],
                              thicks.[thicks.Length - 1]) |]
                (samples |> Array.map (fun (q, _, _) -> q),
                 samples |> Array.map (fun (_, w, _) -> w),
                 samples |> Array.map (fun (_, _, t) -> t))
            let n = 8
            let centre = v3 0.0 108.0 -55.0
            let rings =
                [ for i in 0 .. curve.Length - 1 do
                      let c = curve.[i]
                      let tangent =
                          let a = curve.[max 0 (i - 1)]
                          let d = curve.[min (curve.Length - 1) (i + 1)]
                          let t = d - a
                          t * (1.0 / max 1e-9 (float t.Length))
                      let outward =
                          let o = c - centre
                          let o = o - tangent * float (Vec3.dot o tangent)
                          if float o.Length < 1e-6 then v3 0.0 0.0 1.0
                          else o * (1.0 / float o.Length)
                      let side = Vec3.cross tangent outward
                      let t = float i / float (curve.Length - 1)
                      [ for j in 0 .. n - 1 do
                            let a = 2.0 * Math.PI * float j / float n
                            let q =
                                c + side * (cos a * widths.[i])
                                  + outward * (sin a * thicks.[i])
                            b.AddVertex q (float j / float n, t) (colour t) ] ]
            b.Grid rings true
            let c0 = b.AddVertex curve.[0] (0.5, 0.0) (colour 0.0)
            let c1 = b.AddVertex curve.[curve.Length - 1] (0.5, 1.0) (colour 1.0)
            for j in 0 .. n - 1 do
                b.Tri c0 rings.[0].[(j + 1) % n] rings.[0].[j]
                let last = rings.[rings.Length - 1]
                b.Tri c1 last.[j] last.[(j + 1) % n]

        member b.Ellipsoid (centre: Vec3) (rx, ry, rz) colour =
            let nu, nv = 24, 16
            let rows =
                [ for i in 0 .. nv do
                      let phi = -Math.PI / 2.0 + Math.PI * float i / float nv
                      [ for j in 0 .. nu - 1 do
                            let th = 2.0 * Math.PI * float j / float nu
                            b.AddVertex
                                (v3 (fx centre + cos phi * sin th * rx)
                                    (fy centre + sin phi * ry)
                                    (fz centre + cos phi * cos th * rz))
                                (float j / float nu, float i / float nv) colour ] ]
            b.Grid rows true

        /// Reverse every triangle. Mirrored parts and top-down grids
        /// need it, and the CLI's winding warning says which.
        member _.FlipAll() =
            for i in 0 .. 3 .. idx.Count - 1 do
                let t = idx.[i + 1]
                idx.[i + 1] <- idx.[i + 2]
                idx.[i + 2] <- t

        member _.Build() : Part =
            { Name = name
              Vertices = verts.ToArray(); Uvs = uvs.ToArray()
              Colors = colours.ToArray(); Indices = idx.ToArray()
              TextureName = texture }

    // ---- eyes -----------------------------------------------------------

    let private eyeRing (pts: Vec3[]) (side: string) =
        [| for i in 0 .. 9 -> HeadCage.point pts (sprintf "E%d%s" i side) |]

    let eyeCentre (pts: Vec3[]) (side: string) =
        let ring = eyeRing pts side
        v3 (ring |> Array.averageBy fx) ((ring |> Array.averageBy fy) + 0.3)
           ((ring |> Array.averageBy fz) - 12.5)

    /// The eyeball, recessed behind the aperture ring with a corneal
    /// bulge. Loop 35 pulled it back and shrank it: the cornea had sat
    /// several millimetres in front of the lids, which is why eyes
    /// bulged white in profile. The lids now cover the top of the iris,
    /// and that coverage is most of the difference between an eye at
    /// rest and an eye staring.
    let eyeball (ctx: HeadCage.Context) (pts: Vec3[]) (side: string) : Part =
        let c = eyeCentre pts side
        let r = 14.2 + float ctx.P.EyeSize * 0.4
        let b = Builder((if side = "-" then "eye-left" else "eye-right"), "eye")
        let nu, nv = 36, 24
        let rows =
            [ for i in 0 .. nv do
                  let phi = -Math.PI / 2.0 + Math.PI * float i / float nv
                  [ for j in 0 .. nu - 1 do
                        let th = 2.0 * Math.PI * float j / float nu
                        let dx, dy, dz = cos phi * sin th, sin phi, cos phi * cos th
                        let bulge = 1.4 * exp (-0.5 * ((acos (clamp -1.0 1.0 dz)) / 0.5) ** 2.0)
                        let rr = r + bulge
                        b.AddVertex
                            (v3 (fx c + dx * rr) (fy c + dy * rr) (fz c + dz * rr))
                            (0.5 + dx * 0.5, 0.5 + dy * 0.5) (1.0, 1.0, 1.0) ] ]
        b.Grid rows true
        b.Build()

    /// Lash lines and brows. The upper lash is a real tapered clump
    /// riding the aperture ring, thickest over the iris and flicking a
    /// little at the outer corner; it does more for a stylised eye than
    /// any amount of painted shadow.
    let lashesAndBrows (ctx: HeadCage.Context) (pts: Vec3[]) : Part =
        let p = ctx.P
        let b = Builder("brows", "")
        let dark = Palette.scale p.HairColour 0.75
        for side, sgn in [ "+", 1.0; "-", -1.0 ] do
            let ring = eyeRing pts side
            let upper =
                Array.concat
                    [ [| add ring.[0] (-sgn * 0.5) 0.0 1.0 |]
                      [| for i in 0 .. 5 -> add ring.[i] 0.0 0.5 1.4 |]
                      [| add ring.[5] (sgn * 1.5) 0.5 0.5 |] ]
            b.Tube (if sgn < 0.0 then Array.rev upper else upper)
                [| 0.3; 0.7; 1.0; 1.15; 1.05; 0.85; 0.55; 0.25 |]
                [| 0.35; 0.8; 1.1; 1.2; 1.1; 0.9; 0.6; 0.25 |]
                (fun _ -> (0.05, 0.04, 0.04))
            // Brow: on the orbital ring, about 13 mm above the lash
            // line. The old version floated some 20 mm up as a thin
            // arc, and a high thin arc reads as surprise even on a
            // neutral face. The inner end sits lower than the arch (a
            // raised inner brow is sadness), the arch is two thirds
            // out, and the tail drops away to a point. Widths here are
            // the tube's vertical half-thickness, so the brow is 6-8 mm
            // tall in the middle rather than a drawn line. Loop 35
            // first anchored it to the aperture to get the heights
            // right, and loop 43's blink showed why that can't stay:
            // the brows rode the lids down. The orbital ring doesn't
            // move in a blink, and it does move in brow-raise and
            // brow-lower, which is exactly the brow's own behaviour.
            let o i = HeadCage.point pts (sprintf "O%d%s" i side)
            let lift =
                (if sgn > 0.0 then ctx.BrowLiftL else ctx.BrowLiftR) + float p.BrowHeight * 0.55
            let brow =
                [| add (o 1) (sgn * 0.5) (-3.3 + lift) 1.0
                   add (o 1) (sgn * 7.0) (-0.5 + lift) 2.5
                   add (o 2) (sgn * 1.0) (-3.8 + lift) -0.5
                   add (o 3) (-sgn * 5.0) (-3.4 + lift) 0.8
                   add (o 3) (sgn * 3.5) (-6.4 + lift) -2.0
                   add (o 4) (-sgn * 2.5) (-4.0 + lift) 4.5 |]
            let thick = 1.0 + 0.45 * max -0.6 p.BrowThickness
            b.Tube (if sgn < 0.0 then Array.rev brow else brow)
                ([| 2.3; 3.1; 3.3; 2.9; 2.0; 0.4 |] |> Array.map (fun w -> w * thick))
                ([| 1.4; 1.8; 1.9; 1.7; 1.3; 0.4 |] |> Array.map (fun w -> w * thick))
                (fun _ -> dark)
        b.Build()

    // ---- ears -----------------------------------------------------------

    /// An ear with thickness: concentric rings recessing to a concha, a
    /// rim that turns back into a rear shell, and helix and antihelix
    /// clumps riding the outline. Ears used to be tabs from the front
    /// because they were flat; the rim and the shadow inside it are most
    /// of what an ear is at portrait distance.
    let ear (ctx: HeadCage.Context) (pts: Vec3[]) (side: string) : Part =
        let p = ctx.P
        let sgn = if side = "+" then 1.0 else -1.0
        let skin = Palette.skin p
        let inner = Palette.blend (Palette.scale skin 0.86) (0.78, 0.48, 0.42) 0.25
        let anchor = HeadCage.point pts ("sd5_0" + side)
        let size = 1.0 + float p.EarSize / 70.0
        let cx, cy, cz = fx anchor + sgn * 1.0, fy anchor + 4.0, fz anchor + 4.0
        let b = Builder((if side = "-" then "ear-left" else "ear-right"), "")
        let n = 28
        let outline (scale: float) (out: float) =
            [ for j in 0 .. n - 1 do
                  let a = 2.0 * Math.PI * float j / float n
                  // sin a is up, cos a is toward the face. The lobe is
                  // narrower than the top, and the front edge stays
                  // attached while the back rim stands clear.
                  let lobe = 1.0 - 0.32 * clamp01 ((-sin a - 0.2) / 0.8)
                  v3 (cx + sgn * (out + 7.0 * clamp01 ((0.3 - cos a) / 1.3) * scale))
                     (cy + sin a * 27.0 * size * scale)
                     (cz + cos a * 15.5 * size * scale * lobe + 3.0 * sin a) ]
        let rim, mid = outline 1.0 3.0, outline 0.74 -1.0
        let ring (qs: Vec3 list) colour =
            qs |> List.mapi (fun j q -> b.AddVertex q (float j / float n, 0.5) colour)
        let rRim = ring rim skin
        let rMid = ring mid (Palette.blend skin inner 0.6)
        let rDeep = ring (outline 0.44 -4.5) inner
        let rBack = ring (outline 0.94 -5.0) (Palette.scale skin 0.95)
        b.Grid [ rRim; rMid; rDeep ] true
        b.Grid [ rBack; rRim ] true
        let pit = b.AddVertex (v3 (cx - sgn * 6.0) cy cz) (0.5, 0.5) (Palette.scale inner 0.8)
        let backC = b.AddVertex (v3 (cx - sgn * 8.0) cy cz) (0.5, 0.5) (Palette.scale skin 0.95)
        for j in 0 .. n - 1 do
            b.Tri rDeep.[j] rDeep.[(j + 1) % n] pit
            b.Tri rBack.[(j + 1) % n] rBack.[j] backC
        let arc (qs: Vec3 list) (js: int list) = [| for j in js -> add qs.[j] (sgn * 2.0) 0.0 0.0 |]
        b.Tube (arc rim [ 0; 3; 7; 10; 14; 17; 21 ])
            [| 1.0; 2.6; 3.2; 3.2; 3.0; 2.4; 1.2 |] [| 1.0; 2.4; 3.0; 3.0; 2.8; 2.2; 1.0 |]
            (fun _ -> skin)
        b.Tube (arc mid [ 3; 7; 10; 14; 17 ])
            [| 0.8; 2.0; 2.4; 2.2; 0.9 |] [| 0.8; 1.8; 2.2; 2.0; 0.8 |]
            (fun _ -> skin)
        if sgn > 0.0 then b.FlipAll()
        b.Build()

    // ---- mouth interior -------------------------------------------------

    /// Cavity and tongue. An open jaw used to show the inside of the
    /// skull; now the mouth opening has a dark interior behind it and a
    /// tongue that travels with the jaw.
    let mouthInterior (pts: Vec3[]) : Part =
        let b = Builder("mouth", "")
        let upperLip = HeadCage.point pts "I0"
        let lowerLip = HeadCage.point pts "I8"
        let halfW = abs (fx (HeadCage.point pts "I4+")) + 3.0
        b.Ellipsoid (v3 0.0 (fy upperLip - 2.0) -20.0) (halfW, 19.0, 24.0) (0.16, 0.07, 0.07)
        b.Ellipsoid (v3 0.0 (fy lowerLip - 4.0) (fz lowerLip - 19.0)) (13.0, 5.5, 13.0) (0.50, 0.25, 0.25)
        b.Build()

    let teeth (pts: Vec3[]) : Part =
        let b = Builder("teeth", "teeth")
        let upperLip = HeadCage.point pts "I0"
        let lowerLip = HeadCage.point pts "I8"
        let halfW = abs (fx (HeadCage.point pts "I4+")) - 3.0
        let band (topY: float) (bottomY: float) (frontZ: float) =
            let cols = 13
            let rows =
                [ for (y, inset) in [ topY, 0.0; (topY + bottomY) / 2.0, 1.2; bottomY, 2.5 ] do
                      [ for j in 0 .. cols - 1 do
                            let t = -1.0 + 2.0 * float j / float (cols - 1)
                            b.AddVertex (v3 (t * halfW) y (frontZ + inset - 9.0 * t * t))
                                ((t + 1.0) / 2.0, 0.5) (0.96, 0.94, 0.89) ] ]
            b.Grid rows false
        // Upper teeth hang just behind the upper lip, where a smile can
        // reveal them; lower teeth stand on the jaw.
        band (fy upperLip + 7.0) (fy upperLip - 6.5) (fz upperLip - 7.0)
        band (fy lowerLip + 4.5) (fy lowerLip - 6.0) (fz lowerLip - 8.0)
        b.FlipAll()
        b.Build()

    // ---- hair -----------------------------------------------------------
    // A scalp cap plus two layers of designed locks. The locks are wide,
    // tapered clumps with points, posed by style; the same fixed system
    // becomes a swept short cut, a fringe, a bob, long parted hair, a
    // bun or a curly mop. Strands were the old system's mistake — at
    // this stylisation hair has to read as designed shapes, and a clump
    // with a strand texture does that while alpha cards never did.

    type private Style =
        { Fringe: float; Side: float; Back: float; Wave: float; Volume: float
          Width: float; Thick: float; Sweep: float; Part: float; Parted: bool
          Bun: bool; Flare: float }

    let private styleOf (p: PersonParameters) =
        let lengthScale = clamp 0.78 1.3 (float p.HairLength / 230.0)
        match p.HairStyle with
        | 1 -> { Fringe = 32.0; Side = 20.0; Back = 26.0; Wave = 2.0; Volume = 6.0
                 Width = 15.0; Thick = 3.0; Sweep = 0.12; Part = 0.0; Parted = false
                 Bun = false; Flare = 6.0 }
        | 2 -> { Fringe = 34.0; Side = 92.0 * lengthScale; Back = 86.0 * lengthScale
                 Wave = 4.0; Volume = 7.0; Width = 15.0; Thick = 3.0; Sweep = 0.0
                 Part = 0.0; Parted = false; Bun = false; Flare = 15.0 }
        | 3 -> { Fringe = 2.0; Side = 185.0 * lengthScale; Back = 220.0 * lengthScale
                 Wave = 11.0; Volume = 6.0; Width = 15.0; Thick = 3.0; Sweep = 0.0
                 Part = 1.25; Parted = true; Bun = false; Flare = 21.0 }
        | 4 -> { Fringe = 2.0; Side = 26.0; Back = 26.0; Wave = 1.0; Volume = 4.0
                 Width = 15.0; Thick = 3.0; Sweep = 0.0; Part = 0.9; Parted = false
                 Bun = true; Flare = 3.0 }
        | 5 -> { Fringe = 20.0; Side = 58.0; Back = 68.0; Wave = 15.0; Volume = 13.0
                 Width = 15.0; Thick = 3.0; Sweep = 0.1; Part = 0.0; Parted = false
                 Bun = false; Flare = 18.0 }
        | _ -> { Fringe = 11.0; Side = 6.0; Back = 10.0; Wave = 2.0; Volume = 7.0
                 Width = 13.5; Thick = 2.3; Sweep = 0.30; Part = 0.0; Parted = false
                 Bun = false; Flare = 4.0 }

    let hair (ctx: HeadCage.Context) (pts: Vec3[]) : Part =
        let p = ctx.P
        let st = styleOf p
        let b = Builder("hair", "hair")
        let colour =
            Palette.blend p.HairColour (0.68, 0.68, 0.70)
                (clamp01 ((float p.Age - 46.0) / 34.0) * 0.75)
        // The cap is calibrated from the cage itself — crown, side and
        // occiput — so a broad or deep head keeps its hair on.
        let glab = HeadCage.point pts "glab"
        let crown = HeadCage.point pts "S2_0"
        let backP = HeadCage.point pts "bk4_0"
        let centreY, centreZ = fy glab - 23.0, -62.0
        // Loop 38: the cap now hugs the skull it was calibrated from.
        // Twelve millimetres of clearance on every axis, plus volume
        // applied equally to width, height and depth, put the sides
        // some 16 mm clear of the head and the front edge 20 mm in
        // front of the forehead -- a mushroom, in profile most of all.
        // Clearance is a few millimetres now, and volume mostly goes
        // up, which is where hair actually stands away from a skull.
        let ry = fy crown - centreY + 2.0
        let rx = abs (fx (HeadCage.point pts "sd5_0+")) + 4.0
        let rzBack = abs (fz backP - centreZ) + 4.0

        let capPoint (a: float) (e: float) (off: float) =
            let rz = (70.0 + rzBack) / 2.0 + (70.0 - rzBack) / 2.0 * cos a
            // A superellipse, not an ellipsoid: a cranium stays full
            // almost to the crown, and an ellipsoid cap let the skull
            // poke through at the back.
            let c = (max 0.0 (cos e)) ** 0.62 * (if cos e < 0.0 then -1.0 else 1.0)
            // Fuller corners too: an elliptical plan let the skull's
            // side-back corners poke through the cap.
            let full t = (abs t) ** 0.60 * (if t < 0.0 then -1.0 else 1.0)
            // The skull's side-back corners are fuller than any
            // superellipse that still hugs the forehead, so they get
            // their own clearance. Loop 38 without it showed a pale
            // blob of occiput through every hairstyle.
            let corner =
                13.0 * exp (-(((abs a - 2.25) / 0.72) ** 2.0)) * clamp01 ((e + 0.15) / 0.55)
            v3 ((rx + corner + off * 0.5) * c * full (sin a))
               (centreY + (ry + off) * sin e)
               (centreZ + (rz + corner + off * 0.5) * c * full (cos a))

        // Hairline by angle: forehead, temple recess, sideburn, nape.
        // The temple dip is what stops the cap reading as a swimming cap.
        let hairlineE (a: float) =
            let d = abs a / Math.PI
            // Lower in front (the old line left a tall bare forehead
            // once the brows came down), a temple corner that stays up
            // a while, then a real drop to the sideburn and a nape that
            // reaches the neck. The old nape ended near ear level, so
            // every short cut showed a bare occiput in profile.
            let keys =
                [ 0.0, 0.60; 0.12, 0.64; 0.22, 0.60; 0.34, 0.43
                  0.46, 0.22; 0.54, 0.10; 0.66, -0.08; 0.80, -0.18; 1.0, -0.30 ]
            let e =
                keys |> List.pairwise
                |> List.tryPick (fun ((x0, y0), (x1, y1)) ->
                    if d <= x1 then Some(y0 + (y1 - y0) * (d - x0) / (x1 - x0)) else None)
                |> Option.defaultValue -0.16
            // A hairline is not a ruled curve: a shallow centre dip
            // from the keys above, plus a few millimetres of scallop
            // that varies with the seed, is what stops the edge
            // reading as a wig line.
            e + float p.Hairline * 0.008 * clamp01 ((0.5 - d) / 0.5)
              + 0.030 * sin (a * 9.0 + float (p.Seed % 17) * 1.7) * clamp01 ((0.6 - d) / 0.6)
              + 0.016 * sin (a * 23.0 + float (p.Seed % 7) * 2.3) * clamp01 ((0.6 - d) / 0.6)

        let volume = st.Volume + float p.HairVolume * 0.5
        let na, nv = 48, 12
        let rows =
            [ for i in 0 .. nv do
                  let t = float i / float nv
                  [ for j in 0 .. na - 1 do
                        let a = -Math.PI + 2.0 * Math.PI * float j / float na
                        let e0 = hairlineE a - 0.04
                        let e = e0 + (1.5707 - e0) * (t ** 0.9)
                        // The edge touches skin and thickness builds
                        // away from it; a cap that is full-depth at the
                        // hairline can only ever look like a helmet.
                        let off = volume * (0.15 + 0.85 * clamp01 (t / 0.35))
                        b.AddVertex (capPoint a e off)
                            (float j / float na * 6.0, t)
                            (Palette.blend colour (Palette.skin p)
                                 (0.12 * clamp01 (1.0 - t / 0.10))) ] ]
        b.Grid rows true

        // Locks. Counts never change; only the posing does.
        let locksPerLayer, layers, segs = 19, 2, 11
        for layer in 0 .. layers - 1 do
            for i in 0 .. locksPerLayer - 1 do
                let h1 = Rng.hash2 i (layer * 37 + 5) (p.Seed + 1201)
                let h2 = Rng.hash2 i (layer * 91 + 11) (p.Seed + 1301)
                let a0 =
                    -Math.PI + 2.0 * Math.PI * (float i + 0.5 * float layer + 0.5)
                               / float locksPerLayer
                let a = if a0 > Math.PI then a0 - 2.0 * Math.PI else a0
                let d = abs a / Math.PI
                let hang0 =
                    if d < 0.30 then
                        if st.Parted && d > 0.05 then st.Side * 0.94
                        else st.Fringe * (1.0 - d / 0.30 * 0.25)
                    elif d < 0.58 then st.Side
                    else st.Back
                // Clumped, uneven ends: a fringe whose locks all stop on
                // one line is the most recognisable failure of procedural
                // hair, so lengths vary lock by lock.
                // A sideburn is one lock that keeps going in front of
                // the ear. Without it the short styles ended in a clean
                // arc and the face started abruptly underneath.
                let sideburn =
                    if st.Side < 30.0 && not st.Bun then
                        24.0 * exp (-(((d - 0.47) / 0.045) ** 2.0))
                    else 0.0
                let hang =
                    (max hang0 sideburn) * (0.82 + 0.36 * h1) * (if layer = 1 then 1.07 else 0.95)
                let eEdge0 = hairlineE a
                let phase = h2 * 6.283
                let parting =
                    if d < 0.38 then st.Sweep + p.HairParting * 0.18 else 0.0
                // Parted hair doesn't hang from the forehead: front
                // locks travel out to the temples first, which is the
                // whole difference between a parting and a curtain.
                let hangAngle =
                    if st.Parted && d < 0.60 then
                        // Behind the ear, not at the temple. Front locks
                        // that hung at 85 degrees formed a sheet over
                        // the cheek and a knot where they bent, so the
                        // long-hair profile was mostly hair with a nose
                        // escaping at the edge.
                        (if a >= 0.0 then 1.0 else -1.0) * max (abs a) (1.58 + 0.30 * d + (h2 - 0.5) * 0.16)
                    elif st.Bun && d < 0.38 then
                        (if a >= 0.0 then 1.0 else -1.0) * (0.55 + 0.8 * d)
                    else a + parting
                // Spread the bend as well as the angle: locks that all
                // turn down at the same point on the temple make the
                // knot the earlier log complained about.
                let eEdge =
                    if st.Parted then hairlineE hangAngle + (h1 - 0.5) * 0.10
                    elif st.Bun then hairlineE hangAngle
                    else eEdge0
                let eStart = min 1.38 (max eEdge0 eEdge + 0.52)
                let curve =
                    [| for k in 0 .. segs - 1 do
                           let t = float k / float (segs - 1)
                           if t < 0.45 then
                               let u = t / 0.45
                               let e = eStart + (eEdge - eStart) * (u ** 0.9)
                               capPoint (lerp a hangAngle (u * u)) e
                                   (volume * (1.0 - 0.55 * u) + float layer * 1.2 + 0.2)
                           else
                               let u = (t - 0.45) / 0.55
                               let aa = hangAngle
                               let base' =
                                   capPoint aa eEdge (volume * 0.45 + float layer * 1.2 + 0.2)
                               let mutable x, y, z = fx base', fy base' - hang * u, fz base'
                               if d < 0.30 && not st.Parted then
                                   let out = 4.0 * sin (u * 2.0) - 2.0 * u
                                   x <- x + sin aa * out + cos aa * st.Sweep * u * u * 26.0
                                   z <- z + cos aa * out
                               else
                                   let flare =
                                       st.Flare * sin (min 1.0 (u * 1.12) * Math.PI * 0.60)
                                   let wave = st.Wave * sin (u * 5.2 + phase) * u
                                   // Per-lock drift, so long hair is a set
                                   // of locks going slightly different
                                   // places rather than one extruded sheet.
                                   let drift = (h1 - 0.5) * 26.0 * u * u
                                   x <- x + sin aa * flare + cos aa * (wave + drift)
                                   z <- z + cos aa * flare - sin aa * (wave * 0.6 + drift)
                                        // Only the front and side locks sweep
                                        // back, and only a little: pushing
                                        // every lock back equally gathered
                                        // the whole style into a ponytail.
                                        - (if st.Parted && d < 0.60 then
                                               (2.0 + 12.0 * u) * (1.0 - d / 0.75)
                                           else 0.0)
                                        + st.Wave * 0.45 * cos (u * 5.2 + phase) * u
                               // Short hair follows the skull as it
                               // curves in. Locks that hang straight down
                               // from a low nape stand off the head as
                               // vertical slabs, which is what the back
                               // of the short cut looked like.
                               if hang < 34.0 && not st.Bun then
                                   let hug = 1.0 - 0.16 * u
                                   x <- x * hug
                                   z <- centreZ + (z - centreZ) * hug
                               if st.Bun then
                                   let w = u * u * 0.94
                                   x <- x * (1.0 - w)
                                   y <- y * (1.0 - w) + (fy crown - 6.0) * w
                                   z <- z * (1.0 - w) + (fz backP + 26.0) * w
                               v3 x y z |]
                let w0 = st.Width * (if layer = 0 then 1.06 else 0.90) * (0.9 + 0.2 * h2)
                let widths =
                    [| for k in 0 .. segs - 1 do
                           let t = float k / float (segs - 1)
                           max 0.4
                               (w0 * (0.85 + 0.30 * sin (min 1.0 (t * 1.12) * Math.PI * 0.74))
                                * (1.0 - max 0.0 (t - 0.74) / 0.26 * 0.82)) |]
                let thicks =
                    [| for k in 0 .. segs - 1 ->
                           max 0.5 (st.Thick * (1.0 - float k / float (segs - 1) * 0.68)) |]
                let shade = 0.90 + 0.20 * h1 + float layer * 0.05
                b.Tube curve widths thicks
                    (fun t -> Palette.scale colour (shade * (0.88 + 0.18 * t)))
        // The bun itself. It is always in the mesh — topology is fixed
        // across people — and sits inside the skull when unused.
        if st.Bun then
            b.Ellipsoid (v3 0.0 (fy crown - 2.0) (fz backP + 22.0)) (35.0, 31.0, 31.0)
                (Palette.scale colour 1.02)
        else
            b.Ellipsoid (v3 0.0 (fy crown - 40.0) -70.0) (2.0, 2.0, 2.0) colour
        b.Build()

    // ---- clothes --------------------------------------------------------

    /// A sweater over the bust, built from the cage's own neck and
    /// shoulder rings. The collar height varies with the seed, from a
    /// crew neck to a turtleneck.
    let garment (ctx: HeadCage.Context) (pts: Vec3[]) : Part =
        let p = ctx.P
        let b = Builder("garment", "garment")
        let colour = p.GarmentColour
        let fullRing (prefix: string) =
            [ HeadCage.point pts (prefix + "0") ]
            @ [ for i in 1 .. 14 -> HeadCage.point pts (sprintf "%s%d+" prefix i) ]
            @ [ HeadCage.point pts (prefix + "15") ]
            @ [ for i in 14 .. -1 .. 1 -> HeadCage.point pts (sprintf "%s%d-" prefix i) ]
        let offset (off: float) (dy: float) (q: Vec3) =
            let x, z = fx q, fz q + 64.0
            let l = max 1.0 (sqrt (x * x + z * z))
            v3 (x + x / l * off) (fy q + dy) (fz q + z / l * off)
        let collar = -9.0 + 15.0 * Rng.hash2 7 13 (p.Seed + 331)
        let rings =
            [ fullRing "NM" |> List.map (offset 5.0 collar), Palette.scale colour 0.82
              fullRing "NM" |> List.map (offset 7.5 -7.0), Palette.scale colour 0.88
              fullRing "NB" |> List.map (offset 8.5 0.0), colour
              fullRing "BB" |> List.map (offset 9.5 0.0), colour
              fullRing "BB" |> List.map (offset 11.0 -34.0), Palette.scale colour 0.94 ]
        let rows =
            rings |> List.mapi (fun r (qs, c) ->
                qs |> List.mapi (fun j q -> b.AddVertex q (float j / 7.0, float r * 0.8) c))
        b.Grid rows true
        b.FlipAll()
        b.Build()
