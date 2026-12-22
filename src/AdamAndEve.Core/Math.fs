namespace AdamAndEve.Core

open System

/// A point or displacement in millimetres. Y is up, +Z is out of the face
/// toward the viewer, +X is the subject's left.
[<Struct>]
type Vec3 =
    { X: float<mm>; Y: float<mm>; Z: float<mm> }
    static member Zero = { X = 0.0<mm>; Y = 0.0<mm>; Z = 0.0<mm> }
    static member (+) (a: Vec3, b: Vec3) = { X = a.X + b.X; Y = a.Y + b.Y; Z = a.Z + b.Z }
    static member (-) (a: Vec3, b: Vec3) = { X = a.X - b.X; Y = a.Y - b.Y; Z = a.Z - b.Z }
    static member (*) (a: Vec3, s: float) = { X = a.X * s; Y = a.Y * s; Z = a.Z * s }
    static member (*) (s: float, a: Vec3) = a * s
    member v.Length : float<mm> =
        sqrt (float (v.X * v.X + v.Y * v.Y + v.Z * v.Z)) * 1.0<mm>

module Vec3 =

    let create x y z : Vec3 = { X = x; Y = y; Z = z }

    let dot (a: Vec3) (b: Vec3) : float<mm^2> = a.X * b.X + a.Y * b.Y + a.Z * b.Z

    let cross (a: Vec3) (b: Vec3) : Vec3 =
        // The cross product of two millimetre vectors is in mm^2; every
        // caller normalises immediately, so we divide by 1 mm here rather
        // than dragging an area unit through the normal code.
        { X = (a.Y * b.Z - a.Z * b.Y) / 1.0<mm>
          Y = (a.Z * b.X - a.X * b.Z) / 1.0<mm>
          Z = (a.X * b.Y - a.Y * b.X) / 1.0<mm> }

    /// Unit vector as three bare numbers, which is what a normal is.
    let normalise (v: Vec3) : float * float * float =
        let l = float v.Length
        if l < 1e-9 then (0.0, 0.0, 1.0)
        else (float v.X / l, float v.Y / l, float v.Z / l)

    let lerp (a: Vec3) (b: Vec3) (t: float) : Vec3 = a + (b - a) * t

module Scalar =

    let clamp lo hi x = min hi (max lo x)
    let clamp01 x = clamp 0.0 1.0 x
    let lerp (a: float) (b: float) (t: float) = a + (b - a) * t

    /// Smoothstep with zero first and second derivative at both ends.
    /// Used wherever a displacement has to die out without leaving a
    /// visible crease in the shading.
    let smootherstep (t: float) =
        let t = clamp01 t
        t * t * t * (t * (t * 6.0 - 15.0) + 10.0)

    /// 1 at `x <= a`, 0 at `x >= b`, smooth in between.
    let falloff a b x =
        if a = b then (if x <= a then 1.0 else 0.0)
        else 1.0 - smootherstep ((x - a) / (b - a))

    let gauss (sigma: float) (d: float) =
        let t = d / sigma
        exp (-0.5 * t * t)

    /// Elliptical Gaussian bump centred at (cx, cy).
    let bump cx cy sx sy x y =
        let dx = (x - cx) / sx
        let dy = (y - cy) / sy
        exp (-0.5 * (dx * dx + dy * dy))

    /// A bump with a flatter top and steeper skirts than a Gaussian.
    /// Cheeks, chins and lips all want this shape: a pure Gaussian reads
    /// as a boil, because its curvature is highest exactly where real
    /// soft tissue is flattest.
    let plateau cx cy sx sy power x y =
        let dx = (x - cx) / sx
        let dy = (y - cy) / sy
        exp (-0.5 * ((dx * dx + dy * dy) ** power))

/// A table of (height, value) keys interpolated with monotone cubic
/// Hermite splines (Fritsch-Carlson).
///
/// Catmull-Rom was the obvious first choice and it is the wrong one here:
/// it overshoots. A profile table that goes brow 0, socket -6, cheek -8
/// comes back with a bulge above the brow that nobody asked for, and on a
/// face a 2 mm overshoot is not a rounding error, it is a lump. Monotone
/// interpolation cannot introduce an extremum that is not in the keys.
type Profile = private { Xs: float[]; Ys: float[]; Ms: float[] }

module Profile =

    let create (keys: (float * float) list) : Profile =
        let keys = keys |> List.sortBy fst |> Array.ofList
        let n = keys.Length
        let xs = keys |> Array.map fst
        let ys = keys |> Array.map snd
        let delta =
            Array.init (n - 1) (fun i -> (ys.[i + 1] - ys.[i]) / (xs.[i + 1] - xs.[i]))
        let ms = Array.zeroCreate n
        ms.[0] <- delta.[0]
        ms.[n - 1] <- delta.[n - 2]
        for i in 1 .. n - 2 do
            if delta.[i - 1] * delta.[i] <= 0.0 then
                ms.[i] <- 0.0
            else
                let h0 = xs.[i] - xs.[i - 1]
                let h1 = xs.[i + 1] - xs.[i]
                let w0 = 2.0 * h1 + h0
                let w1 = h1 + 2.0 * h0
                ms.[i] <- (w0 + w1) / (w0 / delta.[i - 1] + w1 / delta.[i])
        { Xs = xs; Ys = ys; Ms = ms }

    let eval (p: Profile) (x: float) : float =
        let n = p.Xs.Length
        if x <= p.Xs.[0] then p.Ys.[0]
        elif x >= p.Xs.[n - 1] then p.Ys.[n - 1]
        else
            let mutable i = 0
            while i < n - 2 && x > p.Xs.[i + 1] do
                i <- i + 1
            let h = p.Xs.[i + 1] - p.Xs.[i]
            let t = (x - p.Xs.[i]) / h
            let t2 = t * t
            let t3 = t2 * t
            (2.0 * t3 - 3.0 * t2 + 1.0) * p.Ys.[i]
            + (t3 - 2.0 * t2 + t) * h * p.Ms.[i]
            + (-2.0 * t3 + 3.0 * t2) * p.Ys.[i + 1]
            + (t3 - t2) * h * p.Ms.[i + 1]

    /// Derivative, by central difference. Only used for shading hints,
    /// where an analytic derivative would buy nothing.
    let slope p x = (eval p (x + 0.5) - eval p (x - 0.5))

/// Deterministic randomness.
///
/// SplitMix64 seeding into xoshiro256**, written out rather than borrowed
/// from System.Random, because System.Random's algorithm is not a stable
/// contract across .NET versions and a seed has to mean the same person
/// next year as it does today.
type Rng =
    private { mutable S: uint64[] }

module Rng =

    let private splitMix (state: uint64 byref) =
        state <- state + 0x9E3779B97F4A7C15UL
        let mutable z = state
        z <- (z ^^^ (z >>> 30)) * 0xBF58476D1CE4E5B9UL
        z <- (z ^^^ (z >>> 27)) * 0x94D049BB133111EBUL
        z ^^^ (z >>> 31)

    let create (seed: int) : Rng =
        let mutable st = uint64 (int64 seed) ^^^ 0xA0761D6478BD642FUL
        { S = Array.init 4 (fun _ -> splitMix &st) }

    let private rotl x k = (x <<< k) ||| (x >>> (64 - k))

    let nextUInt64 (r: Rng) =
        let s = r.S
        let result = rotl (s.[1] * 5UL) 7 * 9UL
        let t = s.[1] <<< 17
        s.[2] <- s.[2] ^^^ s.[0]
        s.[3] <- s.[3] ^^^ s.[1]
        s.[1] <- s.[1] ^^^ s.[2]
        s.[0] <- s.[0] ^^^ s.[3]
        s.[2] <- s.[2] ^^^ t
        s.[3] <- rotl s.[3] 45
        result

    /// Uniform in [0, 1).
    let uniform r = float (nextUInt64 r >>> 11) * (1.0 / 9007199254740992.0)

    let range r lo hi = lo + (hi - lo) * uniform r

    /// Standard normal by Box-Muller, one variate at a time. Discarding
    /// the second variate keeps the stream position independent of how
    /// many normals a caller asked for earlier.
    let normal r =
        let u = max 1e-12 (uniform r)
        let v = uniform r
        sqrt (-2.0 * log u) * cos (2.0 * Math.PI * v)

    /// Normal, truncated so a 4-sigma draw cannot produce a person who
    /// does not exist.
    let normalClamped r limit = Scalar.clamp -limit limit (normal r)

    let pick r (items: 'a[]) = items.[min (items.Length - 1) (int (uniform r * float items.Length))]

    /// A stable hash of an integer lattice point, for texture noise that
    /// must not depend on draw order.
    let hash2 (x: int) (y: int) (seed: int) : float =
        let mutable h = uint64 (int64 x) * 0x9E3779B97F4A7C15UL
        h <- h ^^^ (uint64 (int64 y) * 0xC2B2AE3D27D4EB4FUL)
        h <- h ^^^ (uint64 (int64 seed) * 0x165667B19E3779F9UL)
        h <- (h ^^^ (h >>> 29)) * 0xBF58476D1CE4E5B9UL
        h <- h ^^^ (h >>> 32)
        float (h >>> 11) * (1.0 / 9007199254740992.0)

    /// Value noise with smootherstep interpolation, in [0, 1).
    let noise2 (x: float) (y: float) (seed: int) =
        let xi, yi = floor x, floor y
        let xf, yf = x - xi, y - yi
        let u, v = Scalar.smootherstep xf, Scalar.smootherstep yf
        let a = hash2 (int xi) (int yi) seed
        let b = hash2 (int xi + 1) (int yi) seed
        let c = hash2 (int xi) (int yi + 1) seed
        let d = hash2 (int xi + 1) (int yi + 1) seed
        Scalar.lerp (Scalar.lerp a b u) (Scalar.lerp c d u) v

    /// Fractal noise, `octaves` deep, roughly centred on 0.5.
    let fbm x y seed octaves =
        let mutable sum, amp, norm, fx, fy = 0.0, 1.0, 0.0, x, y
        for i in 0 .. octaves - 1 do
            sum <- sum + amp * noise2 fx fy (seed + i * 7919)
            norm <- norm + amp
            amp <- amp * 0.5
            fx <- fx * 2.03
            fy <- fy * 2.03
        sum / norm
