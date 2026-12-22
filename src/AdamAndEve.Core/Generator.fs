namespace AdamAndEve.Core

/// Assembling a person, and crossing the one boundary where millimetres
/// become metres.
module Generator =

    let private parts (ctx: HeadCage.Context) (basePts: Vec3[]) (expr: Expression) : Part[] =
        // Parts are built from the posed cage, so the lashes ride a
        // blink and the lower teeth ride an open jaw for free.
        let pts = HeadCage.posed ctx expr basePts
        [| HeadCage.headMesh ctx pts
           Parts.eyeball ctx basePts "-"
           Parts.eyeball ctx basePts "+"
           Parts.lashesAndBrows ctx pts
           Parts.ear ctx basePts "-"
           Parts.ear ctx basePts "+"
           Parts.mouthInterior pts
           Parts.teeth pts
           Parts.hair ctx basePts
           Parts.garment ctx basePts |]

    let private toMetres (v: Vec3) =
        (float (Units.toMetres v.X), float (Units.toMetres v.Y), float (Units.toMetres v.Z))

    /// Build a person with every expression attached as a blend shape.
    ///
    /// Blend shapes come from generating the same part again with an
    /// expression applied and subtracting, rather than from a second,
    /// hand-maintained description of what a smile does. Topology is
    /// fixed, so the subtraction is always well defined, and the two can
    /// never drift apart.
    let generate (name: string) (p: PersonParameters) : HeadModel =
        let ctx = HeadCage.context p
        let basePts = HeadCage.morphed ctx
        let neutral = parts ctx basePts Neutral
        let posed = Expressions.all |> Array.map (fun e -> e, parts ctx basePts e)

        let meshes =
            neutral
            |> Array.mapi (fun pi part ->
                let normals = Mesh.normals part.Vertices part.Indices
                { Name = part.Name
                  Positions =
                    part.Vertices
                    |> Array.collect (fun v ->
                        let x, y, z = toMetres v
                        [| float32 x; float32 y; float32 z |])
                  Normals =
                    normals |> Array.collect (fun (x, y, z) -> [| float32 x; float32 y; float32 z |])
                  Uvs = part.Uvs |> Array.collect (fun (u, v) -> [| float32 u; float32 v |])
                  Colors =
                    part.Colors |> Array.collect (fun (r, g, b) -> [| float32 r; float32 g; float32 b |])
                  Indices = part.Indices
                  TextureName = part.TextureName
                  BlendShapes =
                    posed
                    |> Array.choose (fun (expr, ps) ->
                        let other = ps.[pi]
                        let deltas =
                            Array.map2
                                (fun (a: Vec3) (b: Vec3) ->
                                    let x, y, z = toMetres (b - a)
                                    [| float32 x; float32 y; float32 z |])
                                part.Vertices other.Vertices
                            |> Array.concat
                        if deltas |> Array.exists (fun d -> abs d > 1e-6f) then
                            Some { Name = Expressions.name expr; Deltas = deltas }
                        else None) })

        { Name = name
          Meshes = meshes
          Textures = [| Texture.skin ctx; Texture.eye ctx; Texture.hair ctx; Texture.garment ctx; Texture.teeth ctx |]
          ParametersJson = Parameters.toJson name p }

    /// Apply one expression at a weight, returning a model whose vertices
    /// have actually moved. The renderer uses this; a game would rather
    /// keep the blend shapes and let the engine mix them.
    let posed (model: HeadModel) (expression: string) (weight: float32) : HeadModel =
        { model with
            Meshes =
                model.Meshes
                |> Array.map (fun m ->
                    match m.BlendShapes |> Array.tryFind (fun b -> b.Name = expression) with
                    | None -> m
                    | Some b ->
                        { m with
                            Positions =
                                Array.map2 (fun p d -> p + d * weight) m.Positions b.Deltas }) }
