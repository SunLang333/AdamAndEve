namespace AdamAndEve.Core

open System
open Scalar

/// Procedural textures.
///
/// The big colour decisions — skin, lips, blush, nostrils — live on cage
/// control points and subdivide with the surface, so these textures only
/// carry detail: skin grain with freckles, stubble and age lines, the
/// eye, strand direction in the hair, a knit, and tooth separations.
/// The skin map is neutral (centred on white) because it multiplies the
/// vertex colour, and it's painted in the neutral cage's millimetre
/// space, so a freckle field stays on the cheeks it was drawn for.
module Texture =

    let private toByte v = byte (round (clamp01 v * 255.0))

    let private make name w h (shade: int -> int -> float * float * float) : TextureData =
        let rgba = Array.zeroCreate<byte> (w * h * 4)
        for y in 0 .. h - 1 do
            for x in 0 .. w - 1 do
                let r, g, b = shade x y
                let i = (y * w + x) * 4
                rgba.[i] <- toByte r; rgba.[i + 1] <- toByte g
                rgba.[i + 2] <- toByte b; rgba.[i + 3] <- 255uy
        { Name = name; Width = w; Height = h; Rgba = rgba }

    let skin (ctx: HeadCage.Context) : TextureData =
        let p = ctx.P
        let w, h = 768, 768
        let age = clamp01 ((float p.Age - 30.0) / 42.0)
        make "skin" w h (fun px py ->
            // Invert the cage's planar UV: u = .5 + x/380, v = (y+100)/330.
            let x = (float px / float w - 0.5) * 380.0
            let y = (1.0 - float py / float h) * 330.0 - 100.0
            let broad = Rng.fbm (x * 0.02 + 40.0) (y * 0.02) (p.Seed + 11) 3 - 0.5
            let grain = Rng.fbm (x * 0.55) (y * 0.55) (p.Seed + 23) 2 - 0.5
            let mutable c =
                let s = 1.0 + broad * 0.07 + grain * 0.035
                (s, s * 0.995, s * 0.99)

            // Age lines where the face actually folds. Kept faint: the
            // stylisation carries age mostly through shape and hair, and
            // drawn wrinkles turn into scratches if they're allowed to.
            if age > 0.03 then
                let lines =
                    [ 158.0, 34.0; 168.0, 30.0 ]
                    |> List.sumBy (fun (ly, lw) -> bump 0.0 ly lw 1.2 x y)
                let folds =
                    [ -1.0; 1.0 ]
                    |> List.sumBy (fun s ->
                        bump (s * 27.0) 58.0 4.0 13.0 x y
                        + bump (s * 56.0) 114.0 9.0 1.4 x y)
                let s = 1.0 - age * 0.14 * clamp01 (lines + folds)
                let r, g, b = c
                c <- (r * s, g * s, b * s)

            // Freckles across the nose and cheeks.
            if p.Freckles > 0.02 then
                let zone = plateau 0.0 86.0 48.0 22.0 1.2 x y
                let spot = Rng.noise2 (x * 1.5) (y * 1.5) (p.Seed + 401)
                let m = smootherstep (clamp01 ((spot - 0.70) / 0.12)) * zone * p.Freckles
                c <- Palette.blend c (0.62, 0.46, 0.38) (m * 0.75)

            // Stubble over the jaw and upper lip, fading at the cheek
            // line. It's a darkening of the skin, not a painted beard:
            // the old version's beard mask is still in the QA log.
            if p.Stubble > 0.02 then
                let zone =
                    smootherstep (clamp01 ((82.0 - y - abs x * 0.22) / 20.0))
                    * smootherstep (clamp01 ((y + 30.0) / 24.0))
                    * (1.0 - clamp01 (plateau 0.0 41.0 32.0 13.0 1.4 x y))
                    * smootherstep (clamp01 ((95.0 - abs x) / 30.0))
                let n = Rng.fbm (x * 2.4) (y * 2.4) (p.Seed + 607) 2
                let hr, hg, hb = p.HairColour
                let tint = (0.35 + hr, 0.35 + hg, 0.35 + hb)
                c <- Palette.blend c tint (clamp01 (zone * p.Stubble * (0.35 + 0.65 * n)) * 0.55)
            c)

    /// The eye: a clean stylised iris with a limbal ring, radial fibres,
    /// a large pupil and a painted catchlight to back up the renderer's
    /// specular. The sclera stays slightly warm and shaded at the
    /// corners, because a flat white oval is a doll's eye.
    let eye (ctx: HeadCage.Context) : TextureData =
        let p = ctx.P
        let size = 512
        let iris = Palette.scale p.IrisColour 1.28
        make "eye" size size (fun px py ->
            let u = (float px / float size - 0.5) * 2.0
            let v = (0.5 - float py / float size) * 2.0
            let r = sqrt (u * u + v * v)
            let angle = atan2 v u
            // About 13.5 mm of iris on the smaller eyeball, against 17.7 before.
            // A measured iris is about 11.7; this stays generous without
            // filling the whole aperture, so sclera shows at both corners
            // and the lids have something to cover.
            let irisR = 0.48
            let mutable c =
                if r > irisR then
                    let warm = smootherstep (clamp01 ((r - 0.62) / 0.38))
                    Palette.blend (0.97, 0.96, 0.94) (0.82, 0.74, 0.70) warm
                elif r > 0.18 then
                    let t = (r - 0.18) / (irisR - 0.18)
                    let fibres =
                        Rng.fbm (cos angle * 7.0 + 30.0) (sin angle * 7.0 + r * 9.0) (p.Seed + 83) 3
                    // Lighter toward the bottom, the way a real iris
                    // catches light, and a dark limbal ring at the edge.
                    let mutable c =
                        Palette.scale iris (0.72 + 0.75 * fibres + 0.35 * gauss 0.18 (t - 0.25)
                                            - 0.22 * v)
                    c <- Palette.blend c (0.06, 0.05, 0.05)
                             (smootherstep (clamp01 ((t - 0.80) / 0.20)) * 0.9)
                    c
                else
                    let edge = smootherstep (clamp01 ((0.18 - r) / 0.03))
                    Palette.blend (Palette.scale iris 0.6) (0.02, 0.02, 0.025) edge
            // Catchlights: one key, one faint bounce.
            let key = gauss 0.075 (sqrt ((u + 0.15) ** 2.0 + (v - 0.18) ** 2.0))
            let bounce = gauss 0.055 (sqrt ((u - 0.17) ** 2.0 + (v + 0.20) ** 2.0))
            c <- Palette.blend c (1.0, 1.0, 1.0) (clamp01 (key * 0.95 + bounce * 0.35))
            c)

    /// Strand direction for the locks and cap: fine lines along the
    /// length, clumping at two scales, a sheen band, and grey arriving
    /// as individual strands with age. Neutral-ish, because the lock's
    /// vertex colour carries the actual hair colour.
    let hair (ctx: HeadCage.Context) : TextureData =
        let p = ctx.P
        let w, h = 256, 512
        let grey = clamp01 ((float p.Age - 44.0) / 38.0)
        make "hair" w h (fun px py ->
            let u = float px / float w
            let v = float py / float h
            let clump = Rng.fbm (u * 26.0) (v * 2.0) (p.Seed + 101) 2
            let strand = Rng.noise2 (u * 260.0 + clump * 18.0) (v * 4.0) (p.Seed + 103)
            let fine = Rng.noise2 (u * 700.0) (v * 8.0) (p.Seed + 107)
            let s = 0.78 + 0.30 * strand + 0.10 * fine + 0.16 * clump
            let mutable c = (s, s, s)
            if grey > 0.02 then
                let isGrey =
                    smootherstep (clamp01 ((Rng.noise2 (u * 220.0) 3.0 (p.Seed + 109)
                                            - (1.0 - grey)) / 0.08))
                // Grey has to lift dark hair, so it blends toward a
                // bright neutral rather than multiplying down.
                c <- Palette.blend c (2.6, 2.6, 2.7) (isGrey * grey * 0.55)
            c)

    let garment (ctx: HeadCage.Context) : TextureData =
        let p = ctx.P
        make "garment" 256 256 (fun px py ->
            let knit =
                0.92 + 0.10 * sin (float px * 1.9) * sin (float py * 1.4)
                + 0.10 * (Rng.fbm (float px * 0.25) (float py * 0.25) (p.Seed + 501) 2 - 0.5)
            (knit, knit, knit))

    let teeth (_: HeadCage.Context) : TextureData =
        make "teeth" 256 64 (fun px _ ->
            let u = float px / 256.0
            // Separations between teeth, wider at the centre incisors.
            let gap =
                [ 0.5; 0.38; 0.62; 0.27; 0.73; 0.17; 0.83; 0.08; 0.92 ]
                |> List.sumBy (fun g -> gauss 0.006 (u - g))
            let s = 1.0 - 0.35 * clamp01 gap
            (s, s * 0.99, s * 0.96))
