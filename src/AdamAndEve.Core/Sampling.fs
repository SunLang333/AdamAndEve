namespace AdamAndEve.Core

/// Drawing people from a correlated distribution.
///
/// Independent parameters produce people who do not exist: a narrow skull
/// with widely spaced eyes, a heavy jaw under a delicate nose. Real
/// measurements move together, so the sampler draws six latent factors —
/// overall size, skeletal robustness, face length, midface projection,
/// soft-tissue fullness and feature fineness — and lets each parameter
/// load on them before adding its own residual. That is a low-rank
/// covariance matrix written in a form where every number still means
/// something anatomical.
module People =

    open Scalar

    let private mm x = x * 1.0<mm>

    let adam =
        { Parameters.neutral with
            Sex = 0.92; Age = 34.0<year>; Seed = 1013
            HeadWidth = 1.0<mm>; FaceLength = 2.0<mm>; ForeheadSlope = 1.0<mm>
            CheekWidth = 1.5<mm>; CheekProminence = 1.0<mm>; SoftTissue = -1.0<mm>
            JawWidth = 2.0<mm>; JawSharpness = 0.35; ChinProjection = 1.0<mm>
            NoseLength = 2.0<mm>; NoseProjection = 2.0<mm>; BridgeHeight = 1.0<mm>
            EyeDepth = 1.0<mm>; BrowRidge = 1.5<mm>; BrowThickness = 0.25
            MouthWidth = 1.0<mm>; LipFullness = -0.5<mm>; LipColourDepth = 0.25
            HairLength = 42.0<mm>; HairVolume = 1.0<mm>
            SkinTone = 0.30; SkinWarmth = 0.55
            HairColour = (0.09, 0.065, 0.05); IrisColour = (0.20, 0.12, 0.06)
            Stubble = 0.45; HairStyle = 0; GarmentColour = (0.16, 0.28, 0.34)
            Asymmetry = 1.3<mm> }

    let eve =
        { Parameters.neutral with
            Sex = 0.08; Age = 29.0<year>; Seed = 2027
            HeadWidth = -1.0<mm>; FaceLength = -1.0<mm>; ForeheadHeight = 2.0<mm>
            TempleFullness = 1.0<mm>; CheekProminence = 1.8<mm>; SoftTissue = 0.8<mm>
            JawWidth = -2.0<mm>; JawSharpness = -0.15; ChinWidth = -1.5<mm>
            NoseLength = -1.5<mm>; NoseProjection = -1.0<mm>; NoseWidth = -1.0<mm>
            AlaWidth = -1.5<mm>; TipRotation = 2.0<mm>
            EyeSize = 1.2<mm>; BrowHeight = 2.0<mm>; BrowThickness = -0.1
            LidCrease = 0.8; LipFullness = 1.2<mm>; LipColourDepth = 0.75
            HairLength = 300.0<mm>; HairVolume = 3.0<mm>; HairParting = 0.3
            SkinTone = 0.24; SkinWarmth = 0.45
            HairColour = (0.16, 0.10, 0.07); IrisColour = (0.14, 0.20, 0.16)
            Freckles = 0.25; HairStyle = 3; GarmentColour = (0.55, 0.24, 0.20)
            Asymmetry = 1.1<mm> }

    /// Hair and iris colours that actually occur, weighted roughly by how
    /// common they are worldwide rather than by how often they appear in
    /// stock photography.
    let private hairColours =
        [| (0.05, 0.04, 0.04); (0.05, 0.04, 0.04); (0.07, 0.05, 0.04)
           (0.09, 0.065, 0.05); (0.12, 0.08, 0.06); (0.16, 0.10, 0.07)
           (0.22, 0.14, 0.09); (0.30, 0.20, 0.12); (0.45, 0.33, 0.18)
           (0.62, 0.50, 0.32); (0.35, 0.14, 0.07) |]

    /// Sweater colours. A bust in clothes is a character; a bust in
    /// skin is a mannequin, and the contact sheet was full of mannequins.
    let private garmentColours =
        [| (0.16, 0.28, 0.34); (0.55, 0.24, 0.20); (0.20, 0.32, 0.24)
           (0.72, 0.55, 0.30); (0.30, 0.26, 0.42); (0.62, 0.62, 0.64)
           (0.14, 0.15, 0.18); (0.68, 0.38, 0.42); (0.24, 0.42, 0.48)
           (0.80, 0.74, 0.66); (0.42, 0.20, 0.30); (0.18, 0.36, 0.30) |]

    let private irisColours =
        [| (0.10, 0.06, 0.04); (0.10, 0.06, 0.04); (0.14, 0.08, 0.05)
           (0.20, 0.12, 0.06); (0.26, 0.16, 0.08); (0.30, 0.22, 0.12)
           (0.16, 0.22, 0.18); (0.18, 0.26, 0.34); (0.24, 0.32, 0.42)
           (0.28, 0.30, 0.30) |]

    /// One person from one seed, for ever.
    let sample (seed: int) : PersonParameters =
        let r = Rng.create seed
        let n () = Rng.normalClamped r 2.6

        // Latent factors.
        let size, robust, long, midface, soft, fine = n (), n (), n (), n (), n (), n ()
        let sex = if Rng.uniform r < 0.5 then Rng.range r 0.02 0.30 else Rng.range r 0.70 0.98
        let age = clamp 19.0 72.0 (36.0 + 13.0 * n ())
        let skinTone = clamp01 (0.42 + 0.26 * n ())

        /// A parameter: factor loadings, then its own residual.
        let f (loadings: float list) (residual: float) =
            let factors = [ size; robust; long; midface; soft; fine ]
            List.zip loadings factors |> List.sumBy (fun (w, x) -> w * x)
            |> (+) (residual * n ())

        let longHair = sex < 0.5 && Rng.uniform r < 0.78
        { Parameters.neutral with
            Sex = sex
            Age = age * 1.0<year>
            Seed = seed
            HeadWidth = mm (f [ 3.2; 1.6; -0.6; 0.0; 0.4; 0.0 ] 1.6)
            HeadDepth = mm (f [ 3.5; 1.2; 0.0; 0.8; 0.0; 0.0 ] 2.0)
            CraniumHeight = mm (f [ 2.5; 0.0; 1.5; 0.0; 0.0; 0.0 ] 2.5)
            FaceLength = mm (f [ 1.5; 0.0; 4.5; 0.5; -0.8; 0.0 ] 2.0)
            ForeheadHeight = mm (f [ 0.8; 0.0; 2.0; 0.0; 0.0; 0.5 ] 2.6)
            ForeheadSlope = mm (f [ 0.0; 2.0; 0.0; 0.6; 0.0; -0.8 ] 1.8)
            TempleFullness = mm (f [ 0.4; -0.6; 0.0; 0.0; 1.2; 0.0 ] 1.0)
            CheekWidth = mm (f [ 3.4; 2.6; -1.4; 0.6; 0.8; -0.6 ] 1.8)
            CheekProminence = mm (f [ 0.0; 1.2; 0.0; 1.8; 0.6; 0.4 ] 1.2)
            SoftTissue = mm (f [ 0.6; -0.8; -0.6; 0.0; 2.4; 0.0 ] 1.0)
            JawWidth = mm (f [ 2.8; 3.8; -1.2; 0.0; 0.6; -1.0 ] 2.0)
            JawSharpness = clamp -1.0 1.0 (f [ 0.0; 0.28; 0.08; 0.0; -0.30; 0.10 ] 0.18)
            ChinWidth = mm (f [ 1.2; 1.8; 0.0; 0.0; 0.4; -0.8 ] 1.4)
            ChinProjection = mm (f [ 0.0; 1.4; 0.4; 1.2; -0.4; 0.0 ] 1.8)
            ChinLength = mm (f [ 0.8; 0.6; 2.4; 0.0; -0.4; 0.0 ] 1.6)
            NeckWidth = mm (f [ 2.4; 2.4; -0.4; 0.0; 1.6; -0.6 ] 1.8)
            NoseLength = mm (f [ 1.0; 0.6; 2.2; 0.8; 0.0; -0.6 ] 1.8)
            NoseProjection = mm (f [ 0.6; 0.8; 0.4; 2.6; 0.0; -0.4 ] 1.8)
            BridgeHeight = mm (f [ 0.0; 0.8; 0.0; 1.8; 0.0; 0.0 ] 1.6)
            NoseWidth = mm (f [ 1.0; 1.0; -0.4; -0.4; 0.8; -1.4 ] 1.2)
            AlaWidth = mm (f [ 1.2; 0.8; -0.4; -0.6; 0.8; -1.6 ] 1.4)
            TipRotation = mm (f [ 0.0; -0.6; -0.6; 0.4; 0.0; 0.8 ] 1.8)
            EyeSpacing = mm (f [ 2.4; 0.6; 0.0; 0.0; 0.0; 0.0 ] 1.8)
            EyeSize = mm (f [ 0.4; -0.4; 0.0; 0.0; 0.0; 0.8 ] 1.0)
            EyeHeight = mm (f [ 0.0; 0.0; 0.6; 0.0; 0.0; 0.0 ] 1.4)
            EyeDepth = mm (f [ 0.0; 1.0; 0.0; 0.4; -0.8; 0.0 ] 1.0)
            BrowRidge = mm (f [ 0.4; 1.8; 0.0; 0.6; -0.4; -0.6 ] 1.2)
            BrowHeight = mm (f [ 0.0; -0.8; 0.6; 0.0; 0.4; 0.6 ] 1.8)
            BrowThickness = clamp -0.8 1.0 (f [ 0.0; 0.18; 0.0; 0.0; 0.0; -0.10 ] 0.22)
            LidCrease = clamp01 (0.6 + 0.25 * n ())
            MouthWidth = mm (f [ 1.8; 0.8; 0.0; 0.0; 0.6; -0.6 ] 1.8)
            LipFullness = mm (f [ 0.2; -0.4; 0.0; 0.4; 1.4; 0.2 ] 1.1)
            MouthHeight = mm (f [ 0.0; 0.0; 0.8; 0.0; 0.0; 0.0 ] 1.2)
            LipColourDepth = clamp01 (0.45 + 0.25 * n () + (if sex < 0.5 then 0.2 else 0.0))
            EarSize = mm (f [ 1.6; 0.6; 0.6; 0.0; 0.0; 0.0 ] 1.8)
            Hairline = mm (f [ 0.0; 0.6; 0.8; 0.0; 0.0; 0.0 ] 2.6)
            HairLength = mm (if longHair then Rng.range r 170.0 320.0
                             elif sex < 0.5 then Rng.range r 70.0 150.0
                             else Rng.range r 30.0 90.0)
            HairVolume = mm (Rng.range r -2.0 5.0)
            HairParting = Rng.range r -0.6 0.6
            SkinTone = skinTone
            SkinWarmth = clamp01 (0.5 + 0.18 * n ())
            // Darker skin and pale hair do not travel together often, so
            // the colour draw is conditioned rather than independent.
            HairColour =
                let pool =
                    if skinTone > 0.55 then hairColours.[0..4]
                    elif skinTone > 0.35 then hairColours.[0..7]
                    else hairColours
                Rng.pick r pool
            IrisColour =
                let pool = if skinTone > 0.5 then irisColours.[0..4] else irisColours
                Rng.pick r pool
            Freckles = if skinTone < 0.35 && Rng.uniform r < 0.4 then Rng.range r 0.15 0.8 else 0.0
            Stubble = if sex > 0.5 && Rng.uniform r < 0.65 then Rng.range r 0.25 0.9 else 0.0
            HairStyle =
                // Style follows sex and age loosely, the way it does in
                // a real crowd, without making either a rule.
                let u = Rng.uniform r
                if sex < 0.5 then
                    if u < 0.34 then 3 elif u < 0.58 then 2 elif u < 0.74 then 4
                    elif u < 0.88 then 5 else 1
                else
                    if u < 0.42 then 0 elif u < 0.66 then 1 elif u < 0.84 then 5
                    elif u < 0.93 then 2 else 4
            GarmentColour = Rng.pick r garmentColours
            Asymmetry = mm (Rng.range r 0.7 1.9) }

    let describe (p: PersonParameters) : string =
        sprintf "%s, %.0f, seed %d"
            (if p.Sex < 0.5 then "woman" else "man") (float p.Age) p.Seed
