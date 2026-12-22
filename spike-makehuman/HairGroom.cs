namespace MhSpike;

/// <summary>
/// Round 4: the GROOMING DESIGN layer for HairSim. Round 3 tuned physics
/// parameters for seven iterations and established that the missing piece
/// was not a parameter but a design: round-3 Eve had no part, no flow
/// direction and no length design (a centre part fell out of a hash, the
/// front fell wherever gravity took it), and round-3 Adam was an
/// undesigned short mass. This record is the design input the simulator
/// now consumes — the physics (Verlet/PBD + SDF volume collision) is
/// unchanged from round 3; what changes is the rest shape, the flow
/// field, the length map and strand clumping.
///
/// Eve — SIDE PART, long, face-framing layers:
///   * part line offset +0.26 dm to her left of centre, running
///     front-to-back over the crown; every strand flows AWAY from the
///     part (the part is a visible line in 3/4 view, not a hash accident);
///   * front hairline strands are a shorter layer (×0.62, ends ~jaw) and
///     are routed by the descent gate: while a front strand has not
///     cleared the face width laterally (or moved behind the ear plane)
///     its downward flow is suppressed to 10% and its lateral flow is
///     boosted — it must travel over the forehead arc and out past the
///     temples before it may descend. No strand's rest shape points at
///     the face;
///   * strands are grouped into scalp-space clumps that share length,
///     tint and flow parameters and are held together by a cohesion pull
///     in the sim — the mass reads as locks, not independent noodles.
///
/// Adam — SHORT CROP, directional top, shaped hairline:
///   * length graded by root height: crown full (0.30 dm), sides/back
///     fade to ×0.45 low on the head;
///   * top flows forward and slightly to one side (TopForward), fringe
///     is short with tight length jitter (±5%) so the hairline reads as
///     one shaped line instead of a torn edge.
/// </summary>
public sealed record GroomSpec(
    double PartOffset,
    double GateWidth,
    double FrontLenMul,
    double FrontTopLenMul,
    double ClumpCell,
    double Cohesion,
    double TopForward,
    double FadeLow,
    bool TightHairlineJitter)
{
    public static GroomSpec EveSidePart() => new(
        PartOffset: 0.26, GateWidth: 0.55,
        FrontLenMul: 0.62, FrontTopLenMul: 0.78,
        ClumpCell: 0.15, Cohesion: 0.12,
        TopForward: 0.0, FadeLow: 1.0,
        TightHairlineJitter: false);

    public static GroomSpec AdamCrop() => new(
        PartOffset: 0.10, GateWidth: 0.50,
        FrontLenMul: 1.0, FrontTopLenMul: 1.0,
        ClumpCell: 0.13, Cohesion: 0.12,
        TopForward: 0.55, FadeLow: 0.45,
        TightHairlineJitter: true);
}
