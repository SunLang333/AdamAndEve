namespace AdamAndEve.Core

/// Per-vertex displacement for one expression, in metres.
type BlendShape = { Name: string; Deltas: float32[] }

/// One renderable part of a person.
///
/// Positions are metres, Y up, +Z out of the face. Triangles wind
/// counter-clockwise seen from outside. UV v = 1 is the top of the
/// texture image, which is Godot's and OBJ's convention; the texture
/// buffer itself starts with its top row, which is PNG's.
type MeshData =
    { Name: string
      Positions: float32[]
      Normals: float32[]
      Uvs: float32[]
      Colors: float32[]
      Indices: int[]
      TextureName: string
      BlendShapes: BlendShape[] }

    member m.VertexCount = m.Positions.Length / 3
    member m.TriangleCount = m.Indices.Length / 3

type TextureData =
    { Name: string
      Width: int
      Height: int
      Rgba: byte[] }

type HeadModel =
    { Name: string
      Meshes: MeshData[]
      Textures: TextureData[]
      ParametersJson: string }

/// A mesh under construction, in millimetres. Parts build these; the
/// generator converts to metres and attaches blend shapes at the end, so
/// no part code ever has to think about the export unit.
type Part =
    { Name: string
      Vertices: Vec3[]
      Uvs: (float * float)[]
      Colors: (float * float * float)[]
      Indices: int[]
      TextureName: string }

module Mesh =

    /// Area-weighted vertex normals. Area weighting matters here because
    /// the head's rings are deliberately denser around the eyes and lips;
    /// unweighted averaging would let those tiny triangles outvote the
    /// large ones next to them and put a visible band in the shading.
    let normals (vertices: Vec3[]) (indices: int[]) : (float * float * float)[] =
        let acc = Array.create vertices.Length Vec3.Zero
        for t in 0 .. 3 .. indices.Length - 1 do
            let a, b, c = indices.[t], indices.[t + 1], indices.[t + 2]
            let n = Vec3.cross (vertices.[b] - vertices.[a]) (vertices.[c] - vertices.[a])
            acc.[a] <- acc.[a] + n
            acc.[b] <- acc.[b] + n
            acc.[c] <- acc.[c] + n
        acc |> Array.map Vec3.normalise

    /// Indices for a grid of `rows` x `cols` vertices. When `wrap` is set
    /// the last column joins back to the first, which is what a lofted
    /// head needs; the seam vertices are duplicated in the vertex list
    /// anyway so that UV u can run 0..1 without smearing the texture
    /// across the back of the skull.
    let gridIndices rows cols wrap =
        let quads = if wrap then cols else cols - 1
        let idx = ResizeArray<int>((rows - 1) * quads * 6)
        for r in 0 .. rows - 2 do
            for c in 0 .. quads - 1 do
                let c1 = (c + 1) % cols
                let a = r * cols + c
                let b = r * cols + c1
                let d = (r + 1) * cols + c
                let e = (r + 1) * cols + c1
                idx.AddRange [| a; b; d; b; e; d |]
        idx.ToArray()

    /// Weld normals across duplicated seam vertices so the join at the
    /// back of the head does not shade as a crease.
    let weldNormals (normals: (float * float * float)[]) (pairs: (int * int)[]) =
        let out = Array.copy normals
        for a, b in pairs do
            let ax, ay, az = normals.[a]
            let bx, by, bz = normals.[b]
            let sx, sy, sz = ax + bx, ay + by, az + bz
            let l = sqrt (sx * sx + sy * sy + sz * sz)
            let n = if l < 1e-9 then normals.[a] else (sx / l, sy / l, sz / l)
            out.[a] <- n
            out.[b] <- n
        out
