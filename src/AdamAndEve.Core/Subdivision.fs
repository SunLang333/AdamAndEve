namespace AdamAndEve.Core

open System.Collections.Generic

/// Catmull-Clark subdivision with boundaries and semi-sharp creases.
///
/// This module is the architectural replacement for the analytic loft the
/// project started with. A loft can only ask "how far out is the surface
/// at this angle and height?", so every feature had to be a bump in a
/// height field: the nose was a ridge, the lips were two plateaus with a
/// groove painted between them, and there was nowhere for an eye socket
/// to actually end. A control cage asks a different question — where do
/// the loops run? — and subdivision turns a few hundred hand-placed
/// control points, whose edge flow follows the eyes, mouth, nose and jaw,
/// into the smooth surface. The loops carry the anatomy; this module
/// only has to be honest mathematics.
///
/// Catmull-Clark rather than Loop, because the cage is mostly quads and
/// the crease rules below are the standard ones for quad cages. Three
/// kinds of edge get different treatment:
///
///   * ordinary edges use the smooth rules;
///   * boundary edges (the eye apertures and the mouth opening) stay
///     exactly on their control polygon's subdivision curve, so an
///     eyelid margin cannot melt into the cheek;
///   * crease edges carry a sharpness in [0, 1] that blends between the
///     smooth and crease rules and decays by 0.35 per level, which is
///     how the under-jaw turn and the alar groove stay readable without
///     turning into knife edges.
module Subdivision =

    /// A polygon cage: vertices, faces (quads, plus a few triangles where
    /// the flow genuinely needs a pole), and crease sharpness by edge.
    type Cage =
        { Vertices: Vec3[]
          Faces: int[][]
          Creases: Map<int * int, float> }

    let private edgeKey a b = if a < b then (a, b) else (b, a)

    /// One subdivision level. Attributes (UVs, colours) ride through the
    /// same weights as positions, so a lip colour assigned to control
    /// points lands on the subdivided lips rather than near them.
    /// Each attribute is a flat array with `stride` values per vertex.
    let subdivideOnce (cage: Cage) (attributes: (int * float[]) list) =
        let v = cage.Vertices
        let faces = cage.Faces

        // Edge table: key -> index, and the faces on each side.
        let edgeIndex = Dictionary<int * int, int>()
        let edgeKeys = ResizeArray<int * int>()
        let edgeFaces = ResizeArray<ResizeArray<int>>()
        let vertexFaces = Array.init v.Length (fun _ -> ResizeArray<int>())
        let vertexEdges = Array.init v.Length (fun _ -> ResizeArray<int>())

        for fi in 0 .. faces.Length - 1 do
            let f = faces.[fi]
            for i in 0 .. f.Length - 1 do
                let a, b = f.[i], f.[(i + 1) % f.Length]
                vertexFaces.[a].Add fi
                let key = edgeKey a b
                match edgeIndex.TryGetValue key with
                | true, ei -> edgeFaces.[ei].Add fi
                | _ ->
                    let ei = edgeKeys.Count
                    edgeIndex.[key] <- ei
                    edgeKeys.Add key
                    edgeFaces.Add(ResizeArray [ fi ])
                    vertexEdges.[fst key].Add ei
                    vertexEdges.[snd key].Add ei

        // The subdivision rules are linear, so positions and every
        // attribute can share one implementation over flat float arrays.
        // Positions go through in millimetres as bare floats and come
        // back as Vec3 at the end; the unit lives at this boundary.
        let run (stride: int) (data: float[]) : float[] =
            let get i k = data.[i * stride + k]
            let facePts = Array.zeroCreate (faces.Length * stride)
            for fi in 0 .. faces.Length - 1 do
                let f = faces.[fi]
                for k in 0 .. stride - 1 do
                    facePts.[fi * stride + k] <-
                        (f |> Array.sumBy (fun i -> get i k)) / float f.Length

            let edgePts = Array.zeroCreate (edgeKeys.Count * stride)
            for ei in 0 .. edgeKeys.Count - 1 do
                let a, b = edgeKeys.[ei]
                let fs = edgeFaces.[ei]
                let sharp = cage.Creases |> Map.tryFind (a, b) |> Option.defaultValue 0.0
                for k in 0 .. stride - 1 do
                    let crease = (get a k + get b k) / 2.0
                    edgePts.[ei * stride + k] <-
                        if fs.Count = 1 then crease
                        else
                            let smooth =
                                (get a k + get b k + facePts.[fs.[0] * stride + k]
                                 + facePts.[fs.[1] * stride + k]) / 4.0
                            smooth * (1.0 - sharp) + crease * sharp

            let vertexPts = Array.zeroCreate (v.Length * stride)
            for i in 0 .. v.Length - 1 do
                let fs = vertexFaces.[i]
                let es = vertexEdges.[i]
                let other ei = let a, b = edgeKeys.[ei] in if a = i then b else a
                let boundary = [| for ei in es do if edgeFaces.[ei].Count = 1 then ei |]
                let creased =
                    [| for ei in es do
                           match cage.Creases |> Map.tryFind edgeKeys.[ei] with
                           | Some s when s > 0.0 -> (ei, s)
                           | _ -> () |]
                for k in 0 .. stride - 1 do
                    let p = get i k
                    vertexPts.[i * stride + k] <-
                        if boundary.Length >= 2 then
                            // On the boundary curve, exactly.
                            (6.0 * p + get (other boundary.[0]) k
                             + get (other boundary.[1]) k) / 8.0
                        elif creased.Length > 2 then p   // a corner stays put
                        else
                            let n = float fs.Count
                            let fAvg =
                                (fs |> Seq.sumBy (fun fi -> facePts.[fi * stride + k])) / n
                            let rAvg =
                                (es |> Seq.sumBy (fun ei ->
                                    let a, b = edgeKeys.[ei]
                                    (get a k + get b k) / 2.0)) / float es.Count
                            let smooth = (fAvg + 2.0 * rAvg + (n - 3.0) * p) / n
                            if creased.Length = 2 then
                                let s = creased |> Array.map snd |> Array.max
                                let crease =
                                    (6.0 * p + get (other (fst creased.[0])) k
                                     + get (other (fst creased.[1])) k) / 8.0
                                smooth * (1.0 - s) + crease * s
                            else smooth
            Array.concat [ vertexPts; edgePts; facePts ]

        let edgeOffset = v.Length
        let faceOffset = v.Length + edgeKeys.Count
        let newFaces =
            [| for fi in 0 .. faces.Length - 1 do
                   let f = faces.[fi]
                   for i in 0 .. f.Length - 1 do
                       let prev = f.[(i + f.Length - 1) % f.Length]
                       let next = f.[(i + 1) % f.Length]
                       [| f.[i]
                          edgeOffset + edgeIndex.[edgeKey f.[i] next]
                          faceOffset + fi
                          edgeOffset + edgeIndex.[edgeKey prev f.[i]] |] |]

        // Creases split in two and lose sharpness, so a crease is a
        // rounded turn with a readable centre, not a fold in paper.
        let newCreases =
            cage.Creases
            |> Map.toSeq
            |> Seq.collect (fun ((a, b), s) ->
                let s' = s - 0.35
                if s' <= 0.0 || not (edgeIndex.ContainsKey(a, b)) then Seq.empty
                else
                    let m = edgeOffset + edgeIndex.[(a, b)]
                    Seq.ofList [ (edgeKey a m, s'); (edgeKey m b, s') ])
            |> Map.ofSeq

        let positions =
            run 3 (v |> Array.collect (fun p -> [| float p.X; float p.Y; float p.Z |]))
        let newCage =
            { Vertices =
                Array.init (positions.Length / 3) (fun i ->
                    { X = positions.[i * 3] * 1.0<mm>
                      Y = positions.[i * 3 + 1] * 1.0<mm>
                      Z = positions.[i * 3 + 2] * 1.0<mm> })
              Faces = newFaces
              Creases = newCreases }
        newCage, attributes |> List.map (fun (stride, data) -> stride, run stride data)

    /// Subdivide `levels` times.
    let rec subdivide levels cage attributes =
        if levels <= 0 then cage, attributes
        else
            let cage, attributes = subdivideOnce cage attributes
            subdivide (levels - 1) cage attributes

    /// Triangulate a subdivided cage for the renderer. After one level
    /// everything is a quad, and the split is consistent, so topology is
    /// identical for every person by construction.
    let triangles (faces: int[][]) : int[] =
        [| for f in faces do
               for i in 1 .. f.Length - 2 do
                   yield f.[0]; yield f.[i]; yield f.[i + 1] |]

    /// Orient faces consistently, then outward by signed volume.
    ///
    /// The cage is authored as patches and strips, and asking a human to
    /// keep winding consistent across every strip by eye is how this
    /// project once spent two loops photographing the inside of a skull.
    /// The patches only have to agree about which vertices share an edge;
    /// this pass makes them agree about direction, and the test suite
    /// still checks the result independently.
    let orient (vertices: Vec3[]) (faces: int[][]) : int[][] =
        let faces = faces |> Array.map Array.copy
        let byEdge = Dictionary<int * int, ResizeArray<int>>()
        for i in 0 .. faces.Length - 1 do
            let f = faces.[i]
            for k in 0 .. f.Length - 1 do
                let key = edgeKey f.[k] f.[(k + 1) % f.Length]
                match byEdge.TryGetValue key with
                | true, list -> list.Add i
                | _ -> byEdge.[key] <- ResizeArray [ i ]
        let seen = Array.create faces.Length false
        let queue = Queue<int>()
        for start in 0 .. faces.Length - 1 do
            if not seen.[start] then
                seen.[start] <- true
                queue.Enqueue start
                while queue.Count > 0 do
                    let i = queue.Dequeue()
                    let f = faces.[i]
                    for k in 0 .. f.Length - 1 do
                        let a, b = f.[k], f.[(k + 1) % f.Length]
                        for j in byEdge.[edgeKey a b] do
                            if j <> i && not seen.[j] then
                                let g = faces.[j]
                                let sameDirection =
                                    [| for m in 0 .. g.Length - 1 -> g.[m], g.[(m + 1) % g.Length] |]
                                    |> Array.contains (a, b)
                                if sameDirection then faces.[j] <- Array.rev g
                                seen.[j] <- true
                                queue.Enqueue j
        let volume =
            faces |> Array.sumBy (fun f ->
                [ 1 .. f.Length - 2 ]
                |> List.sumBy (fun k ->
                    float (Vec3.dot vertices.[f.[0]]
                               (Vec3.cross vertices.[f.[k]] vertices.[f.[k + 1]]))))
        if volume < 0.0 then faces |> Array.map Array.rev else faces
