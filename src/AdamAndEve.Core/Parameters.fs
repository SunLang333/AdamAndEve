namespace AdamAndEve.Core

open System
open System.Text

/// Everything that makes one person different from another.
///
/// Almost every field is a *deviation* in millimetres from the neutral
/// adult template, not an absolute measurement. Zero is therefore always
/// a plausible person, the distribution can be written as standard
/// deviations around zero, and a slider at rest means something. Absolute
/// anthropometry lives in one place only: the template tables.
type PersonParameters =
    { /// 0 = female-typical, 1 = male-typical. Continuous on purpose;
      /// real dimorphism is a shift in overlapping distributions, not a switch.
      Sex: float
      Age: float<year>
      Seed: int

      // Skull and overall proportions
      HeadWidth: float<mm>
      HeadDepth: float<mm>
      CraniumHeight: float<mm>
      FaceLength: float<mm>
      ForeheadHeight: float<mm>
      ForeheadSlope: float<mm>
      TempleFullness: float<mm>
      CheekWidth: float<mm>
      CheekProminence: float<mm>
      SoftTissue: float<mm>

      // Jaw, chin, neck
      JawWidth: float<mm>
      JawSharpness: float
      ChinWidth: float<mm>
      ChinProjection: float<mm>
      ChinLength: float<mm>
      NeckWidth: float<mm>

      // Nose
      NoseLength: float<mm>
      NoseProjection: float<mm>
      BridgeHeight: float<mm>
      NoseWidth: float<mm>
      AlaWidth: float<mm>
      TipRotation: float<mm>

      // Eyes and brows
      EyeSpacing: float<mm>
      EyeSize: float<mm>
      EyeHeight: float<mm>
      EyeDepth: float<mm>
      BrowRidge: float<mm>
      BrowHeight: float<mm>
      BrowThickness: float
      LidCrease: float

      // Mouth
      MouthWidth: float<mm>
      LipFullness: float<mm>
      MouthHeight: float<mm>
      LipColourDepth: float

      // Ears, hair, skin
      EarSize: float<mm>
      Hairline: float<mm>
      HairLength: float<mm>
      HairVolume: float<mm>
      HairParting: float
      SkinTone: float
      SkinWarmth: float
      HairColour: float * float * float
      IrisColour: float * float * float
      Freckles: float
      Stubble: float
      /// Which designed hairstyle the fixed lock system is posed into:
      /// 0 swept short, 1 fringe, 2 bob, 3 long, 4 bun, 5 curly.
      HairStyle: int
      GarmentColour: float * float * float
      /// How much left/right difference to add. Nobody is symmetric, and
      /// perfect symmetry is one of the things that makes a procedural
      /// face read as a mask.
      Asymmetry: float<mm> }

module Parameters =

    let neutral =
        { Sex = 0.5
          Age = 30.0<year>
          Seed = 0
          HeadWidth = 0.0<mm>; HeadDepth = 0.0<mm>; CraniumHeight = 0.0<mm>
          FaceLength = 0.0<mm>; ForeheadHeight = 0.0<mm>; ForeheadSlope = 0.0<mm>
          TempleFullness = 0.0<mm>; CheekWidth = 0.0<mm>; CheekProminence = 0.0<mm>
          SoftTissue = 0.0<mm>
          JawWidth = 0.0<mm>; JawSharpness = 0.0; ChinWidth = 0.0<mm>
          ChinProjection = 0.0<mm>; ChinLength = 0.0<mm>; NeckWidth = 0.0<mm>
          NoseLength = 0.0<mm>; NoseProjection = 0.0<mm>; BridgeHeight = 0.0<mm>
          NoseWidth = 0.0<mm>; AlaWidth = 0.0<mm>; TipRotation = 0.0<mm>
          EyeSpacing = 0.0<mm>; EyeSize = 0.0<mm>; EyeHeight = 0.0<mm>
          EyeDepth = 0.0<mm>; BrowRidge = 0.0<mm>; BrowHeight = 0.0<mm>
          BrowThickness = 0.0; LidCrease = 0.6
          MouthWidth = 0.0<mm>; LipFullness = 0.0<mm>; MouthHeight = 0.0<mm>
          LipColourDepth = 0.5
          EarSize = 0.0<mm>; Hairline = 0.0<mm>; HairLength = 60.0<mm>
          HairVolume = 0.0<mm>; HairParting = 0.0
          SkinTone = 0.35; SkinWarmth = 0.5
          HairColour = (0.10, 0.07, 0.05); IrisColour = (0.16, 0.09, 0.05)
          Freckles = 0.0; Stubble = 0.0; HairStyle = 0
          GarmentColour = (0.25, 0.30, 0.38); Asymmetry = 1.2<mm> }

    /// Fold sex and age into the shape fields.
    ///
    /// Dimorphism and ageing are applied here, once, rather than being
    /// smeared through the geometry code as a hundred small conditionals.
    /// The directions come from the anthropometry literature; the exact
    /// millimetres are tuned by looking at renders, and the README says so.
    let resolve (p: PersonParameters) : PersonParameters =
        let s = (p.Sex - 0.5) * 2.0            // -1 female-typical .. +1 male-typical
        let a = (float p.Age - 30.0) / 10.0    // decades from thirty
        let old = max 0.0 a
        let young = max 0.0 -a
        let mm x = x * 1.0<mm>
        { p with
            HeadWidth = p.HeadWidth + mm (3.0 * s)
            HeadDepth = p.HeadDepth + mm (4.0 * s)
            CraniumHeight = p.CraniumHeight + mm (2.0 * s)
            FaceLength = p.FaceLength + mm (3.5 * s - 1.0 * young)
            ForeheadSlope = p.ForeheadSlope + mm (4.5 * s)
            TempleFullness = p.TempleFullness + mm (-1.6 * old + 1.0 * young)
            CheekWidth = p.CheekWidth + mm (2.5 * s)
            CheekProminence = p.CheekProminence + mm (-0.5 * s)
            SoftTissue = p.SoftTissue + mm (-0.8 * old + 1.2 * young)
            JawWidth = p.JawWidth + mm (5.5 * s)
            JawSharpness = p.JawSharpness + 0.45 * s - 0.10 * old
            ChinWidth = p.ChinWidth + mm (3.0 * s)
            ChinProjection = p.ChinProjection + mm (2.5 * s + 0.6 * old)
            ChinLength = p.ChinLength + mm (2.0 * s)
            NeckWidth = p.NeckWidth + mm (7.0 * s)
            NoseLength = p.NoseLength + mm (2.0 * s + 1.1 * old)
            NoseProjection = p.NoseProjection + mm (1.5 * s + 0.5 * old)
            BridgeHeight = p.BridgeHeight + mm (1.5 * s)
            NoseWidth = p.NoseWidth + mm (1.2 * s + 0.7 * old)
            AlaWidth = p.AlaWidth + mm (1.5 * s + 0.8 * old)
            TipRotation = p.TipRotation + mm (-1.5 * s - 1.8 * old)
            EyeSpacing = p.EyeSpacing + mm (1.0 * s)
            EyeDepth = p.EyeDepth + mm (1.0 * s + 0.7 * old)
            BrowRidge = p.BrowRidge + mm (3.2 * s)
            BrowHeight = p.BrowHeight + mm (-2.5 * s - 0.8 * old)
            BrowThickness = p.BrowThickness + 0.35 * s
            MouthWidth = p.MouthWidth + mm (2.0 * s)
            LipFullness = p.LipFullness + mm (-0.8 * s - 1.3 * old + 0.6 * young)
            EarSize = p.EarSize + mm (2.0 * s + 1.6 * old)
            Hairline = p.Hairline + mm (4.0 * s + (if s > 0.0 then 3.0 * old else 1.0 * old)) }

    /// Named values, for JSON and for the CLI's --set option.
    let fields (p: PersonParameters) : (string * float) list =
        [ "sex", p.Sex; "age", float p.Age; "seed", float p.Seed
          "headWidth", float p.HeadWidth; "headDepth", float p.HeadDepth
          "craniumHeight", float p.CraniumHeight; "faceLength", float p.FaceLength
          "foreheadHeight", float p.ForeheadHeight; "foreheadSlope", float p.ForeheadSlope
          "templeFullness", float p.TempleFullness; "cheekWidth", float p.CheekWidth
          "cheekProminence", float p.CheekProminence; "softTissue", float p.SoftTissue
          "jawWidth", float p.JawWidth; "jawSharpness", p.JawSharpness
          "chinWidth", float p.ChinWidth; "chinProjection", float p.ChinProjection
          "chinLength", float p.ChinLength; "neckWidth", float p.NeckWidth
          "noseLength", float p.NoseLength; "noseProjection", float p.NoseProjection
          "bridgeHeight", float p.BridgeHeight; "noseWidth", float p.NoseWidth
          "alaWidth", float p.AlaWidth; "tipRotation", float p.TipRotation
          "eyeSpacing", float p.EyeSpacing; "eyeSize", float p.EyeSize
          "eyeHeight", float p.EyeHeight; "eyeDepth", float p.EyeDepth
          "browRidge", float p.BrowRidge; "browHeight", float p.BrowHeight
          "browThickness", p.BrowThickness; "lidCrease", p.LidCrease
          "mouthWidth", float p.MouthWidth; "lipFullness", float p.LipFullness
          "mouthHeight", float p.MouthHeight; "lipColourDepth", p.LipColourDepth
          "earSize", float p.EarSize; "hairline", float p.Hairline
          "hairLength", float p.HairLength; "hairVolume", float p.HairVolume
          "hairParting", p.HairParting; "skinTone", p.SkinTone
          "skinWarmth", p.SkinWarmth; "freckles", p.Freckles
          "stubble", p.Stubble; "hairStyle", float p.HairStyle; "asymmetry", float p.Asymmetry ]

    let toJson (name: string) (p: PersonParameters) : string =
        let sb = StringBuilder()
        let colour label (r, g, b) =
            sb.AppendLine(sprintf "  \"%s\": [%.4f, %.4f, %.4f]," label r g b) |> ignore
        sb.AppendLine "{" |> ignore
        sb.AppendLine(sprintf "  \"name\": \"%s\"," (name.Replace("\\", "\\\\").Replace("\"", "\\\""))) |> ignore
        sb.AppendLine "  \"units\": \"deviations from the neutral adult template, in millimetres unless dimensionless\"," |> ignore
        for k, v in fields p do
            sb.AppendLine(sprintf "  \"%s\": %s," k (v.ToString("0.####", Globalization.CultureInfo.InvariantCulture))) |> ignore
        colour "hairColour" p.HairColour
        let r, g, b = p.IrisColour
        sb.AppendLine(sprintf "  \"irisColour\": [%.4f, %.4f, %.4f]" r g b) |> ignore
        sb.AppendLine "}" |> ignore
        sb.ToString()
