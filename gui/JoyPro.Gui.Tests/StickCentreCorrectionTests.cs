using System;
using System.Diagnostics;
using JoyPro.Ffb.Core.Output;
using JoyPro.VJoy;
using Xunit;

namespace JoyPro.Gui.Tests;

/// <summary>The virtual joystick takes out what force feedback moved by itself (the game's trim, the autopilot).</summary>
[Collection("ProcessEnvironment")]
public class StickCentreCorrectionTests : IDisposable
{
    private const int Max = 32767;
    private static readonly Guid Stick = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private readonly string? _before = Environment.GetEnvironmentVariable(StickCentreShare.PrefixVariable);

    public StickCentreCorrectionTests() => Environment.SetEnvironmentVariable(StickCentreShare.PrefixVariable, "JoyPro2.Test." + Guid.NewGuid().ToString("N"));

    public void Dispose() => Environment.SetEnvironmentVariable(StickCentreShare.PrefixVariable, _before);

    private static byte[] State(double x, double y, double z = 0)
    {
        byte[] state = new byte[ForwardingTable.StateSize];
        double[] axes = [x, y, z];
        for (int i = 0; i < axes.Length; i++)
            BitConverter.TryWriteBytes(state.AsSpan(i * 4, 4), (int)Math.Round((axes[i] + 1) * Max / 2));
        return state;
    }

    private static double Axis(ReadOnlySpan<byte> state, int axis) => BitConverter.ToInt32(state.Slice(axis * 4, 4)) * 2.0 / Max - 1;

    private static bool Run(StickCentreCorrection correction, ref long now, double seconds)
    {
        bool changed = false;
        for (double t = 0; t < seconds; t += 0.01)
        {
            now += Stopwatch.Frequency / 100;
            changed |= correction.Refresh(now);
        }

        return changed;
    }

    [Fact]
    public void Centre_IsTakenOut_OfTheStickOnly_WithoutAJump_AndGoesAgain()
    {
        long now = Stopwatch.GetTimestamp();
        using StickCentreShare writer = new(StickCentreShare.Stick);
        using StickCentreCorrection correction = new([Other, Stick], 0, Max);
        byte[] hands = State(0.3, -0.2, 0.5);
        Assert.False(Run(correction, ref now, 0.1));
        Assert.False(correction.Active);
        Assert.Equal(0.3, Axis(correction.Apply(1, hands), 0), 3);

        writer.Write(Stick, 0.3, -0.2, 0, 60);
        now += 3 * Stopwatch.Frequency;         // looks for the block every two seconds
        Assert.True(correction.Refresh(now));
        Assert.True(correction.Active);
        Assert.True(correction.Changed(1));
        Assert.False(correction.Changed(0));
        double first = Axis(correction.Apply(1, hands), 0);
        correction.Refresh(now + Stopwatch.Frequency / 100);
        double second = Axis(correction.Apply(1, hands), 0);
        Assert.InRange(0.3 - first, 0.02, 0.09);        // at most 4 travels per second
        Assert.InRange(first - second, 0.03, 0.05);
        now += Stopwatch.Frequency / 100;
        Run(correction, ref now, 0.5);
        Assert.Equal(0, Axis(correction.Apply(1, hands), 0), 3);
        Assert.Equal(0, Axis(correction.Apply(1, hands), 1), 3);
        Assert.Equal(0.5, Axis(correction.Apply(1, hands), 2), 3);
        Assert.Equal(0.3, Axis(correction.Apply(0, hands), 0), 3);
        Assert.Equal(0.2, Axis(correction.Apply(1, State(0.5, -0.2)), 0), 3);   // a push by hand gets through

        writer.Clear();
        Assert.True(Run(correction, ref now, 0.5));
        Assert.False(correction.Active);
        Assert.Equal(0.3, Axis(correction.Apply(1, hands), 0), 3);
    }

    [Fact]
    public void Pedals_HaveOneAxis_AndAnUnknownDeviceChangesNothing()
    {
        long now = Stopwatch.GetTimestamp();
        using StickCentreShare writer = new(StickCentreShare.Pedals);
        writer.Write(Other, 0.4, 0.4, 0, 60);
        using StickCentreCorrection correction = new([Stick, Other], 0, Max);
        Run(correction, ref now, 1);
        Assert.Equal(0, Axis(correction.Apply(1, State(0.4, 0.4)), 0), 3);
        Assert.Equal(0.4, Axis(correction.Apply(1, State(0.4, 0.4)), 1), 3);
        using StickCentreCorrection stranger = new([Stick], 0, Max);
        Run(stranger, ref now, 1);
        Assert.False(stranger.Active);
        Assert.Equal(0.4, Axis(stranger.Apply(0, State(0.4, 0.4)), 0), 3);
    }

    [Fact]
    public void Refresh_AndApply_AllocateNothing()
    {
        long now = Stopwatch.GetTimestamp();
        using StickCentreShare writer = new(StickCentreShare.Stick);
        writer.Write(Stick, 0.3, 0.1, 0.05, 60);
        using StickCentreCorrection correction = new([Stick], 0, Max);
        byte[] hands = State(0.3, 0.1);
        Run(correction, ref now, 1);
        correction.Apply(0, hands);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            now += Stopwatch.Frequency / 1000;
            correction.Refresh(now);
            correction.Apply(0, hands);
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 4096);
    }
}
