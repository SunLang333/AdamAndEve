namespace AdamAndEve.Core

open System
open System.Collections.Generic

/// Expressions are displacements of cage control points, so one set works
/// on every person the sampler produces and the loops carry the movement
/// the way they would in a hand-rigged character.
type Expression =
    | Neutral
    | Smile
    | BrowRaise
    | BrowLower
    | JawOpen
    | Blink
    | Squint

module Expressions =
    let all = [| Smile; BrowRaise; BrowLower; JawOpen; Blink; Squint |]
    let name =
        function
        | Neutral -> "neutral"
        | Smile -> "smile"
        | BrowRaise -> "brow-raise"
        | BrowLower -> "brow-lower"
        | JawOpen -> "jaw-open"
        | Blink -> "blink"
        | Squint -> "squint"
    let names = all |> Array.map name
    let parse (s: string) =
        all |> Array.tryFind (fun e -> name e = s.ToLowerInvariant()) |> Option.defaultValue Neutral

/// Skin and lip colour, shared by the cage, the parts and the painter.
module Palette =

    let private mix (a: float * float * float) (b: float * float * float) t =
        let ar, ag, ab = a
        let br, bg, bb = b
        (Scalar.lerp ar br t, Scalar.lerp ag bg t, Scalar.lerp ab bb t)

    /// Skin albedo from a 0..1 depth and a warmth control. The ramp goes
    /// through three stops rather than a straight line, because a
    /// straight line from pale to deep passes through grey.
    let skin (p: PersonParameters) =
        let pale = (0.95, 0.81, 0.73)
        let mid = (0.78, 0.58, 0.45)
        let deep = (0.43, 0.29, 0.21)
        let base' =
            if p.SkinTone < 0.5 then mix pale mid (p.SkinTone * 2.0)
            else mix mid deep ((p.SkinTone - 0.5) * 2.0)
        let r, g, b = base'
        let w = (p.SkinWarmth - 0.5) * 0.10
        (Scalar.clamp01 (r + w), g, Scalar.clamp01 (b - w * 0.8))

    let scale (r, g, b) s = (Scalar.clamp01 (r * s), Scalar.clamp01 (g * s), Scalar.clamp01 (b * s))
    let blend a b t = mix a b (Scalar.clamp01 t)

    let lip (p: PersonParameters) =
        let natural = blend (skin p) (0.66, 0.36, 0.33) 0.70
        blend natural (0.62, 0.30, 0.29) (p.LipColourDepth * 0.5)

/// The hand-authored control cage, and everything that moves it.
///
/// The cage is written as patches of named control points in millimetres,
/// because that is the form a person can argue with: "the outer eye
/// corner sits at x 51, y 117" is a claim you can check against a render.
/// Its edge flow follows the layout production topology uses, learned
/// from the research in docs/open-source-research.md and authored here
/// from scratch — no vertex of it comes from another project:
///
///   * three concentric rings around each eye (orbital, lid crease,
///     aperture), with the aperture left as a real opening;
///   * four rings around the mouth (perioral, vermilion, lip roll,
///     parting), also a real opening, with a nasolabial chain running
///     from the alar groove down past the mouth corner;
///   * a nose built as centreline, dorsum edge and side wall, ending in
///     alar wings whose underside fans into a recessed nostril pit;
///   * cheek, jaw and under-jaw rows that turn under along a creased
///     mandible line into the neck rings;
///   * a skull that runs longitudinally from the forehead, over the
///     crown and down the back, joined to the face by a side patch.
///
/// The proportions are deliberately stylised rather than measured: eyes
/// larger than life, a shorter cranium, a smaller nose and mouth, fuller
/// cheeks. The analytic surface this replaces aimed at realism and
/// landed on uncanny; a coherent stylised head is the target now, and
/// where the two conflict the cage chooses coherent.
module HeadCage =

    open Scalar

    let private v3 x y z : Vec3 = { X = x * 1.0<mm>; Y = y * 1.0<mm>; Z = z * 1.0<mm> }

    // ---- authoring the half cage ---------------------------------------
    // x >= 0 only. Centreline points (x = 0) are shared when the cage is
    // mirrored, so the seam cannot open.

    let private buildHalf () =
        let pts = Dictionary<string, Vec3>()
        let faces = ResizeArray<string[]>()
        let creases = ResizeArray<string * string * float>()
        let p name x y z =
            pts.[name] <- v3 x y z
            name
        let row prefix coords =
            coords |> List.mapi (fun i (x, y, z) -> p (sprintf "%s%d" prefix i) x y z)
        let quad a b c d = faces.Add [| a; b; c; d |]
        let tri a b c = faces.Add [| a; b; c |]
        let strip (a: string list) (b: string list) =
            for i in 0 .. a.Length - 2 do quad a.[i] a.[i + 1] b.[i + 1] b.[i]
        let grid rows = rows |> List.pairwise |> List.iter (fun (a, b) -> strip a b)
        let ringStrip (a: string list) (b: string list) =
            let n = a.Length
            for i in 0 .. n - 1 do quad a.[i] a.[(i + 1) % n] b.[(i + 1) % n] b.[i]
        let creaseChain sharp (names: string list) =
            names |> List.pairwise |> List.iter (fun (a, b) -> creases.Add(a, b, sharp))

        // Forehead: three rows, then a brow row whose middle points are
        // the top of the orbital ring, so the brow ridge is where the
        // forehead flow actually meets the eye loops.
        let A = row "A" [ 0.,192.,-12.; 17.,191.,-14.; 34.,188.,-20.; 50.,184.,-32.; 64.,177.,-50.; 73.,166.,-68. ]
        let B = row "B" [ 0.,174.,-2.; 17.,174.,-3.; 34.,172.,-9.; 50.,169.,-21.; 64.,163.,-40.; 74.,155.,-60. ]
        let C = row "C" [ 0.,156.,4.; 17.,157.,5.; 34.,155.,2.; 50.,152.,-9.; 64.,147.,-28.; 75.,141.,-50. ]

        // Eye rings, inner corner first and running over the top.
        // Appeal pass (loop 35): the aperture came down from 35 x 13.5 mm
        // to 32 x 10.2 with a flatter top line, because a tall round
        // opening with its peak over the inner third is a surprised
        // doll's eye no matter what sits in it. The crease ring dropped
        // with it, so the lid platform is a few millimetres of skin
        // rather than a second forehead, and the orbital top came down
        // to where the brow actually lives. Inner corners sit 35 mm
        // apart against a 38 mm nose, which is the old rule of thumb.
        let O = row "O" [ 9.,117.,-5.; 12.,132.,1.; 26.,137.,5.; 43.,137.,3.; 59.,130.,-8.
                          67.,117.,-20.; 63.,100.,-15.; 48.,94.,-2.; 28.,94.,2.; 13.,102.,0. ]
        let L = row "L" [ 13.,114.,-4.; 16.,122.,-1.; 26.,125.5,2.; 40.,125.,1.; 52.,122.,-5.
                          57.,115.,-12.; 53.,104.,-8.; 42.,100.5,-3.; 27.,100.5,-1.; 15.,105.,-3. ]
        let E = row "E" [ 17.5,113.5,-2.; 20.,117.,0.; 27.,119.,1.5; 38.,118.6,1.; 45.5,117.,-1.5
                          49.5,115.,-5.; 46.,110.5,-3.; 38.,108.8,-1.5; 27.,109.,-0.5; 20.,110.,-1.5 ]
        let glab = p "glab" 0. 139. 4.
        let t1 = p "t1" 73. 129. -44.
        grid [ A; B; C; [ glab; O.[1]; O.[2]; O.[3]; O.[4]; t1 ] ]
        ringStrip O L
        ringStrip L E
        creaseChain 0.35 (L @ [ L.[0] ])          // the lid crease

        let s1 = p "s1" 77. 113. -50.
        let s2 = p "s2" 77. 94. -47.
        quad O.[4] O.[5] s1 t1
        quad O.[5] O.[6] s2 s1

        // Cheek through jaw. The first column is the nasolabial chain;
        // the last row tucks under the creased mandible line.
        let K  = [ p "k0" 14. 90. 3.; p "k1" 31. 88. 10.; p "k2" 50. 89. 7.; p "k3" 66. 92. -12.; s2 ]
        let M  = row "M"  [ 23.,81.,3.; 38.,78.,10.; 55.,78.,5.; 69.,80.,-13.; 77.,82.,-45. ]
        let CR = row "CR" [ 24.,63.,4.; 39.,62.,9.; 56.,62.,3.; 70.,64.,-15.; 74.,66.,-45. ]
        let PR = row "PR" [ 28.,50.,6.; 43.,48.,7.; 57.,47.,-1.; 67.,48.,-18.; 70.,50.,-46. ]
        let J  = row "J"  [ 35.,31.,3.; 47.,30.,1.; 58.,31.,-10.; 65.,33.,-30.; 63.,35.,-58. ]
        let U  = row "U"  [ 28.,13.,-2.; 41.,11.,-8.; 52.,12.,-22.; 58.,15.,-42.; 59.,19.,-62. ]
        strip [ O.[9]; O.[8]; O.[7]; O.[6] ] K.[0..3]
        tri O.[6] s2 K.[3]
        grid [ K; M; CR; PR; J; U ]
        creaseChain 0.6 J                          // mandible line
        creaseChain 0.45 [ K.[0]; M.[0]; CR.[0]; PR.[0] ]   // alar groove into nasolabial

        // Nose: centreline, dorsum edge, side wall. The wall's top
        // points belong to the orbital ring and the cheek, which is what
        // ties the nose into the face instead of sitting it on top.
        // Loop 41 gave the nose planes rather than more size: a
        // narrower dorsum edge, a tip that stands a little proud of
        // the supratip above and the columella below it, and alar
        // wings that curl under instead of fading into the cheek.
        let NC = [ glab; p "n1" 0. 127. 6.; p "n2" 0. 112. 12.; p "n3" 0. 97. 17.
                   p "n4" 0. 86. 21.5; p "tip" 0. 78. 27.5; p "n6" 0. 71. 22.; p "n7" 0. 64. 13. ]
        let ND = row "ND" [ 6.,139.,3.; 5.,126.,3.; 6.,111.,8.; 7.,97.,15.
                            8.,86.,18.5; 7.5,78.,23.; 6.5,71.,17.; 5.,64.,11. ]
        let NW = [ O.[1]; O.[0]; O.[9]; K.[0]; p "w4" 17. 85. 7.
                   p "at" 19. 80. 15.; p "ao" 20. 73. 10.; p "ab" 16.5 65. 7. ]
        for i in 0 .. 6 do
            quad NC.[i] ND.[i] ND.[i + 1] NC.[i + 1]
            if i < 6 then quad ND.[i] NW.[i] NW.[i + 1] ND.[i + 1]
        // The alar underside fans into a recessed nostril pit, so the
        // nostril is a place in the topology, not a dark smudge of paint.
        let npit = p "npit" 10.5 67.5 2.
        for a, b in [ ND.[6], NW.[6]; NW.[6], NW.[7]; NW.[7], ND.[7]; ND.[7], ND.[6] ] do
            tri a b npit
        tri K.[0] NW.[4] M.[0]
        tri NW.[4] NW.[5] M.[0]
        quad NW.[5] NW.[6] CR.[0] M.[0]
        tri NW.[6] NW.[7] CR.[0]
        creaseChain 0.5 ND.[2..6]
        creaseChain 0.5 NW.[4..7]   // the alar rim

        // Mouth rings: upper centre, around the corner, to lower centre.
        // Loop 36: wider, fuller, and level. The cage numbers already
        // claimed a 54 mm mouth, but Catmull-Clark pulls a corner
        // toward its neighbours and the lip colour faded before it,
        // so renders measured nearer 41 mm -- small against the eyes
        // and downturned, because the corner also sat a touch below
        // the parting line and shading did the rest. Corners now end
        // a millimetre above the centre line, under the inner edge of
        // the iris, and the lower lip carries real volume.
        let I  = row "I"  [ 0.,42.2,9.5; 6.5,42.2,9.5; 13.,42.3,9.5; 19.5,42.8,8.5; 26.,43.4,6.
                            19.5,42.6,8.5; 13.,42.1,9.5; 6.5,42.,9.5; 0.,42.,9.5 ]
        let LR = row "LR" [ 0.,46.4,10.5; 7.,47.2,12.; 14.,46.6,12.; 20.5,45.4,10.5; 28.,43.6,6.5
                            20.5,39.,10.5; 14.,36.8,12.2; 7.,36.,12.2; 0.,36.3,11.5 ]
        let V  = row "V"  [ 0.,49.5,8.5; 7.,50.5,10.5; 14.,50.,10.5; 21.5,48.5,8.5; 30.,43.8,5.5
                            22.,35.,8.5; 15.,32.6,10.5; 7.,31.9,10.5; 0.,32.2,9.5 ]
        let R  = [ p "r0" 0. 57. 7.; p "r1" 9. 57. 7.; p "r2" 19. 55. 7.; PR.[0]
                   p "r4" 35. 43. 4.; p "r5" 30. 30. 3.; p "r6" 20. 21. 3.
                   p "r7" 10. 18. 3.; p "r8" 0. 18. 4. ]
        strip R V; strip V LR; strip LR I
        creaseChain 0.4 V
        strip [ NC.[7]; ND.[7]; NW.[7]; CR.[0] ] [ R.[0]; R.[1]; R.[2]; PR.[0] ]
        tri PR.[0] R.[4] J.[0]
        tri R.[4] R.[5] J.[0]
        tri R.[5] U.[0] J.[0]
        let CH = [ p "ch0" 0. 5. 14.; p "ch1" 11. 4. 12.5; p "ch2" 20. 7. 5.; U.[0] ]
        strip [ R.[8]; R.[7]; R.[6]; R.[5] ] CH

        // Skull, longitudinally: forehead top, over the crown, down the
        // back. A side patch joins the mask's side chain to the skull's,
        // with the ear sitting on its middle column.
        let S1 = row "S1_" [ 0.,215.,-50.; 20.,214.,-52.; 38.,211.,-58.; 54.,205.,-70.; 67.,197.,-86.; 74.,185.,-102. ]
        let S2 = row "S2_" [ 0.,229.,-90.; 19.,228.,-92.; 36.,225.,-98.; 50.,219.,-110.; 61.,210.,-126.; 68.,197.,-142. ]
        let S3 = row "S3_" [ 0.,222.,-134.; 21.,221.,-136.; 40.,217.,-142.; 54.,210.,-152.; 64.,198.,-162.; 69.,183.,-168. ]
        let maskSide = [ A.[5]; B.[5]; C.[5]; t1; s1; s2; M.[4]; CR.[4]; PR.[4]; J.[4]; U.[4] ]
        let sidePts =
            [ [ 78.,158.,-92.; 76.,160.,-128.; 70.,162.,-160. ]
              [ 79.,142.,-88.; 77.,144.,-126.; 71.,146.,-158. ]
              [ 78.,129.,-86.; 77.,130.,-124.; 71.,132.,-154. ]
              [ 79.,113.,-88.; 76.,114.,-124.; 70.,116.,-150. ]
              [ 78.,94.,-88.; 75.,95.,-122.; 68.,97.,-146. ]
              [ 77.,80.,-88.; 73.,81.,-120.; 65.,83.,-140. ]
              [ 74.,64.,-86.; 70.,65.,-116.; 61.,67.,-132. ]
              [ 70.,48.,-84.; 66.,49.,-110.; 56.,51.,-122. ]
              [ 66.,34.,-82.; 61.,35.,-104.; 50.,37.,-110. ]
              [ 60.,18.,-80.; 54.,19.,-98.; 44.,22.,-102. ] ]
        let SD =
            [ A.[5]; S1.[5]; S2.[5]; S3.[5] ]
            :: [ for i in 1 .. 10 ->
                     maskSide.[i]
                     :: (sidePts.[i - 1]
                         |> List.mapi (fun j (x, y, z) -> p (sprintf "sd%d_%d" i j) x y z)) ]
        grid SD
        // Back rows: an authored centre and side per level, with the
        // columns between them on a fixed curve. The levels are the
        // modelling decision; the columns just have to not surprise.
        let backCentres =
            [ 196.,-176.; 172.,-183.; 148.,-186.; 122.,-186.; 98.,-182.
              75.,-174.; 53.,-162.; 34.,-146.; 18.,-128.; 6.,-112. ]
        let BK =
            [ for i, (cy, cz) in List.indexed backCentres do
                  let i = i + 1
                  let side = pts.[SD.[i].[3]]
                  let sx, sy, sz = float side.X, float side.Y, float side.Z
                  [ for j, f in List.indexed [ 0.; 0.38; 0.66; 0.85; 0.96 ] ->
                        p (sprintf "bk%d_%d" i j) (sx * f)
                            (cy + (sy - cy) * (f ** 1.6)) (cz + (sz - cz) * (f ** 2.2)) ]
                  @ [ SD.[i].[3] ] ]
        grid ([ A; S1; S2; S3 ] @ BK)

        // Neck and shoulders. The head's whole bottom boundary — under
        // the chin, under the jaw, around the side and across the back —
        // is one chain, and the neck rings hang from it directly.
        let BTM = CH @ U.[1..] @ [ SD.[10].[1]; SD.[10].[2]; SD.[10].[3] ] @ List.rev BK.[9].[0..4]
        let NT = row "NT" [ 0.,-8.,-12.; 11.,-9.,-13.; 20.,-8.,-16.; 28.,-6.,-22.; 35.,-4.,-32.
                            40.,-2.,-44.; 44.,0.,-56.; 46.,1.,-68.; 46.,2.,-80.; 43.,3.,-92.
                            38.,4.,-100.; 36.,5.,-104.; 32.,5.,-108.; 25.,5.,-111.; 15.,5.,-112.; 0.,5.,-112. ]
        let NM = row "NM" [ 0.,-36.,-14.; 13.,-36.,-15.; 23.,-35.,-18.; 31.,-34.,-25.; 38.,-33.,-36.
                            43.,-32.,-50.; 46.,-32.,-64.; 48.,-32.,-76.; 48.,-32.,-88.; 45.,-31.,-99.
                            41.,-31.,-106.; 38.,-30.,-110.; 34.,-30.,-113.; 27.,-30.,-115.; 16.,-30.,-116.; 0.,-30.,-116. ]
        let NB = row "NB" [ 0.,-56.,-10.; 18.,-64.,-12.; 34.,-63.,-16.; 48.,-62.,-24.; 60.,-61.,-36.
                            70.,-60.,-52.; 78.,-59.,-68.; 82.,-58.,-82.; 83.,-58.,-94.; 80.,-57.,-104.
                            74.,-57.,-110.; 68.,-56.,-114.; 58.,-56.,-117.; 44.,-56.,-119.; 24.,-56.,-120.; 0.,-56.,-120. ]
        let BB = row "BB" [ 0.,-96.,-6.; 28.,-96.,-8.; 54.,-95.,-14.; 78.,-86.,-24.; 98.,-80.,-40.
                            108.,-76.,-60.; 116.,-72.,-80.; 118.,-72.,-96.; 115.,-76.,-108.; 108.,-82.,-118.
                            98.,-89.,-124.; 86.,-89.,-128.; 70.,-89.,-131.; 50.,-89.,-133.; 26.,-89.,-134.; 0.,-89.,-134. ]
        grid [ BTM; NT; NM; NB; BB ]
        let cap = p "cap" 0. -98. -70.
        for i in 0 .. BB.Length - 2 do tri BB.[i] BB.[i + 1] cap

        // Stylisation pass over the authored tables: a shorter cranium
        // and less depth than measured anthropometry, slightly wider at
        // the cheeks. Kept as one visible transform rather than baked
        // into every number above, so the tables stay arguable.
        for name in List.ofSeq pts.Keys do
            let q = pts.[name]
            let mutable x, y, z = float q.X, float q.Y, float q.Z
            if y > 140.0 then y <- 140.0 + (y - 140.0) * 0.79
            if z < -70.0 then z <- -70.0 + (z + 70.0) * 0.83
            if y > 60.0 && x > 50.0 then x <- x * 1.03
            pts.[name] <- v3 x y z
        pts, faces, creases

    // ---- the full cage --------------------------------------------------

    let private halfPts, halfFaces, halfCreases = buildHalf ()

    /// Control point names. A trailing + or - is the side (+x is the
    /// subject's left); centreline points have no suffix.
    let Names : string[] =
        [| for name in halfPts.Keys do
               if float halfPts.[name].X = 0.0 then yield name
               else yield name + "+"; yield name + "-" |]
        |> Array.sort

    let private indexOf = Names |> Array.mapi (fun i n -> n, i) |> Map.ofArray

    let NeutralPoints : Vec3[] =
        Names |> Array.map (fun name ->
            if name.EndsWith "+" then halfPts.[name.[.. name.Length - 2]]
            elif name.EndsWith "-" then
                let q = halfPts.[name.[.. name.Length - 2]]
                { q with X = -q.X }
            else halfPts.[name])

    let private resolveName (name: string) (side: string) =
        if float halfPts.[name].X = 0.0 then name else name + side

    let Faces : int[][] =
        [| for f in halfFaces do
               yield f |> Array.map (fun n -> indexOf.[resolveName n "+"])
               yield f |> Array.rev |> Array.map (fun n -> indexOf.[resolveName n "-"]) |]
        |> Subdivision.orient NeutralPoints

    let Creases : Map<int * int, float> =
        [ for a, b, s in halfCreases do
              for side in [ "+"; "-" ] do
                  let i, j = indexOf.[resolveName a side], indexOf.[resolveName b side]
                  yield (min i j, max i j), s ]
        |> Map.ofList

    let ControlVertexCount = Names.Length
    let ControlFaceCount = Faces.Length
    let SubdivisionLevels = 3

    /// The base name of a control point, without its side.
    let baseName (name: string) =
        if name.EndsWith "+" || name.EndsWith "-" then name.[.. name.Length - 2] else name

    let point (pts: Vec3[]) (name: string) = pts.[indexOf.[name]]

    // ---- per-person context ---------------------------------------------

    type Context =
        { P: PersonParameters
          BrowLiftL: float; BrowLiftR: float
          EyeYL: float; EyeYR: float
          MouthCornerL: float; MouthCornerR: float
          CheekL: float; CheekR: float
          NoseLean: float }

    let context (p0: PersonParameters) : Context =
        let p = Parameters.resolve p0
        let r = Rng.create (p.Seed * 31 + 7)
        let a = float p.Asymmetry
        let d scale = Rng.normalClamped r 2.0 * a * scale
        { P = p
          BrowLiftL = d 0.8; BrowLiftR = d 0.8
          EyeYL = d 0.35; EyeYR = d 0.35
          MouthCornerL = d 0.6; MouthCornerR = d 0.6
          CheekL = d 0.7; CheekR = d 0.7
          NoseLean = d 0.5 }

    // ---- morphs ---------------------------------------------------------
    // The parameter system drives control points, grouped by the loops
    // they belong to. A parameter in millimetres moves its group by about
    // that many millimetres, with the gains below chosen from renders:
    // the first population sheets were one mask in several wigs, so the
    // shape gains are larger than strict anthropometry would ask for.

    let private hasPrefix (prefixes: string list) (name: string) =
        prefixes |> List.exists (fun pre -> name.StartsWith pre)

    let private isOneOf (names: string list) (name: string) = names |> List.contains name

    /// Apply one person's parameters to the neutral cage.
    let morphed (ctx: Context) : Vec3[] =
        let p = ctx.P
        let f (x: float<mm>) = float x
        NeutralPoints
        |> Array.mapi (fun i q ->
            let full = Names.[i]
            let n = baseName full
            let side = if full.EndsWith "-" then -1.0 elif full.EndsWith "+" then 1.0 else 0.0
            let mutable x, y, z = float q.X, float q.Y, float q.Z
            let ax = abs x

            // Overall proportions.
            let faceW = clamp01 (y / 140.0)
            if y > 0.0 then y <- y + f p.FaceLength * faceW
            if y > 140.0 then
                y <- y + f p.CraniumHeight * (y - 140.0) / 75.0
                       + f p.ForeheadHeight * clamp01 ((y - 140.0) / 45.0) * 0.7
            if ax > 30.0 then
                x <- x + side * f p.HeadWidth * (ax - 30.0) / 50.0
                           * (0.35 + 0.65 * clamp01 ((y - 80.0) / 70.0))
            if z < -40.0 then z <- z - f p.HeadDepth * (-z - 40.0) / 110.0
            if hasPrefix [ "A"; "B" ] n then z <- z - f p.ForeheadSlope * 0.8
            if isOneOf [ "C4"; "C5"; "t1"; "B4"; "B5" ] n then
                x <- x + side * f p.TempleFullness
                z <- z + f p.TempleFullness * 0.4

            // Cheeks, jaw, chin, neck.
            let cheekRow = hasPrefix [ "k"; "M"; "CR" ] n && n.Length <= 3
            let jawRow = hasPrefix [ "PR"; "J"; "U" ] n
            if cheekRow && ax > 20.0 then x <- x + side * f p.CheekWidth * (ax - 20.0) / 45.0 * 0.95
            if isOneOf [ "k1"; "k2"; "M1"; "M2"; "CR1" ] n then
                z <- z + f p.CheekProminence * 1.1 + (if side > 0.0 then ctx.CheekL else ctx.CheekR)
            if jawRow && ax > 24.0 then
                let w = (ax - 24.0) / 40.0
                x <- x + side * f p.JawWidth * w * 0.85
                if n.StartsWith "U" then
                    // A sharp jaw tucks under; a soft one stays full.
                    x <- x - side * p.JawSharpness * 4.0 * w
                    y <- y + p.JawSharpness * 2.0
                if n.StartsWith "J" then z <- z + p.JawSharpness * 2.5 * w
            if cheekRow || jawRow then
                z <- z + f p.SoftTissue * 0.55
                if ax > 35.0 then x <- x + side * f p.SoftTissue * 0.5
            if hasPrefix [ "ch" ] n || n = "U0" then
                z <- z + f p.ChinProjection * 1.1
                if ax > 5.0 then x <- x + side * f p.ChinWidth * 0.7
                y <- y - f p.ChinLength * 0.8
            if isOneOf [ "r6"; "r7"; "r8" ] n then y <- y - f p.ChinLength * 0.35
            if hasPrefix [ "NT"; "NM" ] n && ax > 10.0 then
                x <- x + side * f p.NeckWidth * ax / 48.0 * 0.9
            if hasPrefix [ "NB"; "BB" ] n && ax > 30.0 then
                x <- x + side * (f p.NeckWidth * 0.8 + p.Sex * 10.0 - 5.0) * ax / 115.0

            // Eyes and brow. Rings scale about the eye centre, the
            // aperture most and the orbital ring least, so a bigger eye
            // doesn't drag the cheek with it.
            if hasPrefix [ "E"; "L"; "O" ] n && n.Length = 2 then
                let w = if n.[0] = 'E' then 1.0 elif n.[0] = 'L' then 0.7 else 0.38
                let cx, cy = 33.0, 117.0
                let s = 1.0 + f p.EyeSize * 0.045 * w
                x <- side * (cx + (ax - cx) * s) + side * f p.EyeSpacing * 0.55
                y <- cy + (y - cy) * (1.0 + f p.EyeSize * 0.035 * w) + f p.EyeHeight
                     + (if side > 0.0 then ctx.EyeYL else ctx.EyeYR)
                z <- z - f p.EyeDepth * w
                if isOneOf [ "O1"; "O2"; "O3"; "O4" ] n then
                    z <- z + f p.BrowRidge * 1.1
                    y <- y + f p.BrowHeight * 0.35
            if n = "glab" then z <- z + f p.BrowRidge * 0.7

            // Nose, about its base. Shared wall points at the top stay
            // with the eye and cheek; the free nose moves as one piece.
            let noseFree =
                isOneOf [ "n1"; "n2"; "n3"; "n4"; "tip"; "n6"; "n7"; "w4"; "at"; "ao"; "ab"; "npit" ] n
                || n.StartsWith "ND"
            if noseFree then
                let lenW = clamp01 ((132.0 - y) / 65.0)
                y <- y - f p.NoseLength * lenW
                z <- 8.0 + (z - 8.0) * (1.0 + f p.NoseProjection * 0.035)
                if isOneOf [ "n1"; "n2"; "ND1"; "ND2" ] n then z <- z + f p.BridgeHeight
                if ax > 3.0 then x <- x + side * f p.NoseWidth * ax / 18.0 * 0.8
                if isOneOf [ "at"; "ao"; "ab" ] n then x <- x + side * f p.AlaWidth * 0.8
                if isOneOf [ "tip"; "ND5"; "n6"; "ND6" ] n then y <- y + f p.TipRotation * 0.9
                x <- x + ctx.NoseLean * lenW

            // Mouth.
            if hasPrefix [ "I"; "LR"; "V" ] n || isOneOf [ "r0"; "r1"; "r2"; "r4"; "r5"; "r6"; "r7"; "r8" ] n then
                let inner = if n.StartsWith "r" then 0.45 else 1.0
                if ax > 4.0 then x <- x + side * f p.MouthWidth * ax / 26.0 * inner
                y <- y + f p.MouthHeight
                if hasPrefix [ "LR"; "V" ] n then
                    z <- z + clamp -1.6 1.6 (f p.LipFullness) * 0.8
                    y <- 41.5 + (y - 41.5) * (1.0 + clamp -1.6 1.6 (f p.LipFullness) * 0.045)
                if isOneOf [ "I4"; "LR4"; "V4"; "r4" ] n then
                    y <- y + (if side > 0.0 then ctx.MouthCornerL else ctx.MouthCornerR)
            v3 x y z)

    // ---- expressions ----------------------------------------------------
    // Displacements by control-point group. The lashes, brows, teeth and
    // tongue are built from the posed cage, so they follow without a
    // second description of what a blink or an open jaw does.

    let posed (ctx: Context) (expr: Expression) (basePts: Vec3[]) : Vec3[] =
        if expr = Neutral then basePts
        else
            (basePts
            |> Array.mapi (fun i q ->
                let full = Names.[i]
                let n = baseName full
                let side = if full.EndsWith "-" then -1.0 elif full.EndsWith "+" then 1.0 else 0.0
                let mutable x, y, z = float q.X, float q.Y, float q.Z
                let move dx dy dz = x <- x + dx; y <- y + dy; z <- z + dz
                match expr with
                | Neutral -> ()
                | Smile ->
                    // Corners travel up and out along the nasolabial
                    // chain, cheeks lift, lower lids follow a little, and
                    // the mouth opens just enough to show upper teeth.
                    if isOneOf [ "I4"; "LR4"; "V4" ] n then move (side * 4.0) 7.0 1.0
                    elif n = "r4" then move (side * 3.0) 6.0 1.0
                    elif isOneOf [ "I3"; "LR3"; "V3"; "I5"; "LR5"; "V5" ] n then move (side * 2.0) 4.0 1.0
                    elif isOneOf [ "I0"; "I1"; "I2" ] n then move 0.0 2.5 0.0
                    elif isOneOf [ "I6"; "I7"; "I8" ] n then move 0.0 -3.0 0.0
                    elif isOneOf [ "LR0"; "LR1"; "LR2"; "V0"; "V1"; "V2" ] n then move 0.0 2.0 0.5
                    elif isOneOf [ "LR6"; "LR7"; "LR8"; "V6"; "V7"; "V8" ] n then move 0.0 -1.5 0.5
                    elif isOneOf [ "M0"; "M1"; "CR0"; "CR1"; "k1" ] n then move 0.0 3.5 2.5
                    elif isOneOf [ "M2"; "CR2"; "PR1" ] n then move 0.0 2.5 1.5
                    elif isOneOf [ "E6"; "E7"; "E8"; "L6"; "L7"; "L8" ] n then move 0.0 2.0 0.0
                    elif isOneOf [ "r5"; "PR0" ] n then move (side * 1.5) 3.0 1.0
                | BrowRaise ->
                    if isOneOf [ "O1"; "O2"; "O3"; "O4"; "glab" ] n then move 0.0 6.0 -1.0
                    elif hasPrefix [ "C" ] n && n.Length = 2 then move 0.0 3.5 -0.5
                    elif isOneOf [ "L1"; "L2"; "L3"; "L4" ] n then move 0.0 3.0 0.0
                    elif isOneOf [ "E1"; "E2"; "E3"; "E4" ] n then move 0.0 2.0 0.0
                | BrowLower ->
                    if isOneOf [ "O1"; "O2" ] n then move (-side * 3.0) -6.0 2.0
                    elif isOneOf [ "O3"; "O4" ] n then move (-side * 1.5) -4.0 1.0
                    elif n = "glab" then move 0.0 -4.0 2.5
                    elif isOneOf [ "L1"; "L2"; "L3" ] n then move 0.0 -3.0 0.5
                    elif isOneOf [ "E1"; "E2"; "E3" ] n then move 0.0 -2.0 0.0
                    elif isOneOf [ "I4"; "V4"; "r4" ] n then move 0.0 -2.0 0.0
                | Blink | Squint ->
                    let k = if expr = Blink then 1.0 else 0.5
                    // The upper aperture travels down to the lower line;
                    // the crease ring follows partway, which is what a
                    // real lid fold does.
                    let drop =
                        match n with
                        | "E1" -> 7.0 | "E2" -> 9.0 | "E3" -> 8.6 | "E4" -> 6.5
                        | "E0" | "E5" -> 1.0
                        | "L1" -> 3.5 | "L2" -> 4.5 | "L3" -> 4.2 | "L4" -> 3.0
                        | _ -> 0.0
                    // The closed lid also comes forward over the
                    // cornea; dropping it straight down left the iris
                    // poking out underneath.
                    if drop > 0.0 then
                        move 0.0 (-drop * k) ((if n.StartsWith "E" then 6.0 else 3.0) * k)
                    if isOneOf [ "E6"; "E7"; "E8" ] n then move 0.0 (1.5 * k) 0.0
                    if expr = Squint && isOneOf [ "O1"; "O2"; "O3" ] n then move 0.0 -3.0 1.0
                | JawOpen ->
                    // Rotation about the jaw joint under the ear, weighted
                    // by group: chin and lower lip travel furthest, the
                    // mandible angle barely moves, the neck stays.
                    let w =
                        if isOneOf [ "I5"; "I6"; "I7"; "I8"; "LR5"; "LR6"; "LR7"; "LR8"
                                     "V5"; "V6"; "V7"; "V8" ] n then 0.92
                        elif isOneOf [ "r5"; "r6"; "r7"; "r8" ] n then 0.9
                        elif hasPrefix [ "ch" ] n then 1.0
                        elif isOneOf [ "I4"; "LR4"; "V4"; "r4" ] n then 0.45
                        elif n.StartsWith "U" then 0.72 - 0.12 * float (int n.[1] - int '0')
                        elif n.StartsWith "J" then 0.42 - 0.08 * float (int n.[1] - int '0')
                        elif hasPrefix [ "NT" ] n then 0.10
                        else 0.0
                    if w > 0.0 then
                        let jointY, jointZ = 104.0, -72.0
                        let angle = 0.30 * w
                        let dy, dz = y - jointY, z - jointZ
                        y <- jointY + dy * cos angle - dz * sin angle
                        z <- jointZ + dy * sin angle + dz * cos angle
                v3 x y z))

    // ---- the subdivided head --------------------------------------------

    /// Vertex colours on the cage. Lips, blush and the nostril pits are
    /// assigned to control points and subdivided with the surface, so
    /// colour follows topology instead of being projected onto it.
    let private cageColours (ctx: Context) : (float * float * float)[] =
        let p = ctx.P
        let skin = Palette.skin p
        let lip = Palette.lip p
        let blush = Palette.blend skin (0.80, 0.45, 0.40) (0.42 - 0.22 * p.SkinTone)
        Names
        |> Array.map (fun full ->
            let n = baseName full
            if n.StartsWith "LR" then lip
            elif n.StartsWith "V" then Palette.blend lip skin 0.30
            elif n.StartsWith "I" then Palette.scale lip 0.72
            elif n = "npit" then Palette.scale skin 0.30
            elif isOneOf [ "M1"; "CR1" ] n then blush
            elif isOneOf [ "k1"; "M2"; "CR2"; "PR1" ] n then Palette.blend skin blush 0.55
            elif isOneOf [ "tip"; "ND5"; "ao" ] n then Palette.blend skin blush 0.35
            elif hasPrefix [ "E"; "L" ] n && n.Length = 2 then
                Palette.blend (Palette.scale skin 0.94) blush 0.18
            elif hasPrefix [ "O" ] n && n.Length = 2 then Palette.scale skin 0.97
            elif n.StartsWith "U" || hasPrefix [ "NT" ] n then Palette.scale skin 0.93
            else skin)

    /// The head: cage in, three levels of Catmull-Clark out. UVs are a
    /// front planar map of the neutral cage, which is where the painter
    /// puts freckles, stubble and age lines; hair covers the back, and
    /// the detail texture is subtle enough that the wrap never shows.
    let headMesh (ctx: Context) (pts: Vec3[]) : Part =
        let uvs =
            NeutralPoints |> Array.collect (fun q ->
                [| 0.5 + float q.X / 380.0; (float q.Y + 100.0) / 330.0 |])
        let colours =
            cageColours ctx |> Array.collect (fun (r, g, b) -> [| r; g; b |])
        let cage, attrs =
            Subdivision.subdivide SubdivisionLevels
                { Vertices = pts; Faces = Faces; Creases = Creases }
                [ 2, uvs; 3, colours ]
        let uvData = snd attrs.[0]
        let colourData = snd attrs.[1]
        { Name = "head"
          Vertices = cage.Vertices
          Uvs = Array.init cage.Vertices.Length (fun i -> uvData.[i * 2], uvData.[i * 2 + 1])
          Colors =
            Array.init cage.Vertices.Length (fun i ->
                colourData.[i * 3], colourData.[i * 3 + 1], colourData.[i * 3 + 2])
          Indices = Subdivision.triangles cage.Faces
          TextureName = "skin" }
