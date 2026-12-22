namespace AdamAndEve.Core

/// Units of measure used throughout the core.
///
/// The whole head is modelled in millimetres, because that is the unit
/// anthropometry is published in and the unit a person can sanity-check
/// ("the nose sticks out 22 mm" means something; 0.022 does not).
/// Metres appear exactly once, at the export boundary, because that is
/// what Godot and OBJ consumers expect. Keeping the two apart in the
/// type system means a millimetre value cannot silently leak into a
/// metre buffer, which is the single most likely scale bug in a project
/// like this.
[<Measure>] type mm
[<Measure>] type m
[<Measure>] type rad
[<Measure>] type deg
[<Measure>] type year

module Units =

    let mmPerMetre : float<mm/m> = 1000.0<mm/m>

    let toMetres (x: float<mm>) : float<m> = x / mmPerMetre
    let toMillimetres (x: float<m>) : float<mm> = x * mmPerMetre

    let degreesToRadians (d: float<deg>) : float<rad> =
        d * (System.Math.PI / 180.0) * 1.0<rad/deg>

    let radiansToDegrees (r: float<rad>) : float<deg> =
        r * (180.0 / System.Math.PI) * 1.0<deg/rad>

    /// Drop the unit. Used only where an array buffer or an external API
    /// genuinely wants a bare number, so that every such place is visible
    /// in a search for "bare".
    let inline bare (x: float<'u>) : float = float x
