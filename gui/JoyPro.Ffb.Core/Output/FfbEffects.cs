namespace JoyPro.Ffb.Core.Output;

/// <summary>The effect types a sink node produces. They map 1:1 onto DirectInput condition/constant/periodic effects.</summary>
public enum FfbEffectType
{
    ConstantForce,
    Spring,
    Damper,
    Friction,
    Periodic,
    Inertia,

    /// <summary>Not a force: how far the game itself moves the stick (<see cref="StickCentreShare"/>). The runtime takes
    /// these commands out before the mixer. Magnitude = the centre, Coefficient = the tolerance.</summary>
    GameCentre
}

public enum FfbAxis
{
    X = 0,
    Y = 1
}

public enum FfbWaveform
{
    Sine,
    Square,
    Triangle,
    SawUp,
    SawDown
}

/// <summary>One effect on one device axis for one tick.</summary>
/// <remarks>
/// Units, all normalised to the device's full force:
///   ConstantForce: Magnitude -1..1 (sign = direction).
///   Spring: Centre -1..1 (stick position), Coefficient 0..1 (force per unit of deflection), Saturation 0..1 (force cap).
///     DeadBand 0..1: no force within this distance of the centre.
///   Damper/Friction/Inertia: Coefficient 0..1.
///   Periodic: Magnitude 0..1, FrequencyHz, Waveform.
/// Duration is finite on purpose: the runtime refreshes every effect every tick, so a hung loop or crashed process
/// leaves the stick silent after at most Duration (hardware backends must download it as the DirectInput duration).
/// Tag is the effect name of the sink ("buffet", ...) for the per-game switches; Slot (0..5) separates effects of
/// the same type on one axis (same slot: the strongest wins).
/// </remarks>
public readonly record struct FfbEffectCommand(
    string Device,
    FfbAxis Axis,
    FfbEffectType Type,
    double Magnitude = 0,
    double Centre = 0,
    double Coefficient = 0,
    double Saturation = 1,
    double FrequencyHz = 0,
    FfbWaveform Waveform = FfbWaveform.Sine,
    double DurationSeconds = 0,
    string SourceNodeId = "",
    string Tag = "",
    int Slot = 0,
    double DeadBand = 0)
{
    /// <summary>The strongest force this effect can produce, used for the gain cap and for "is it silent".</summary>
    public double PeakForce => Type switch
    {
        FfbEffectType.ConstantForce or FfbEffectType.Periodic => Math.Abs(Magnitude),
        // The furthest the stick can be from the centre: twice the travel, less the dead zone (end stops).
        FfbEffectType.Spring => Math.Min(Math.Abs(Coefficient) * (DeadBand > 0 ? Math.Max(0, 1 + Math.Abs(Centre) - DeadBand) : 2), Math.Abs(Saturation)),
        FfbEffectType.GameCentre => 0,
        _ => Math.Abs(Coefficient)
    };
}

public static class FfbWaveforms
{
    /// <summary>Value of a waveform at a phase in cycles (0..1 repeats), -1..1.</summary>
    public static double Sample(FfbWaveform waveform, double phaseCycles)
    {
        var p = phaseCycles - Math.Floor(phaseCycles);
        return waveform switch
        {
            FfbWaveform.Sine => Math.Sin(2 * Math.PI * p),
            FfbWaveform.Square => p < 0.5 ? 1 : -1,
            FfbWaveform.Triangle => p < 0.25 ? 4 * p : p < 0.75 ? 2 - 4 * p : 4 * p - 4,
            FfbWaveform.SawUp => 2 * p - 1,
            FfbWaveform.SawDown => 1 - 2 * p,
            _ => 0
        };
    }
}
