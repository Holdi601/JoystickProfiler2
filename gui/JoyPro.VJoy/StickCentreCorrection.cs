using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using JoyPro.Ffb.Core.Output;

namespace JoyPro.VJoy;

/// <summary>Takes the movement that force feedback gives the stick (the game's trim, the autopilot) out of the axes
/// before they go to the game; see <see cref="StickCentreShare"/>. Runs on the forwarder's loop and allocates nothing
/// there.</summary>
internal sealed class StickCentreCorrection : IDisposable
{
    private const double OpenEverySeconds = 2;

    /// <summary>The correction follows at most this fast (travel per second), so its begin and end are no jump.</summary>
    private const double TravelPerSecond = 4;

    private readonly StickCentreShare[] _shares = [new(StickCentreShare.Stick), new(StickCentreShare.Pedals)];
    private readonly Entry[] _entries = new Entry[2];
    private readonly Guid[] _sources;
    private readonly byte[] _state = new byte[ForwardingTable.StateSize];
    private readonly double _middle;
    private readonly double _half;
    private long _nextOpen;
    private long _last;

    private struct Entry
    {
        public bool Open;
        public int Source;
        public double X;
        public double Y;
        public double Hold;
        public bool Changed;
    }

    /// <param name="sources">The forwarder's devices (DirectInput instance guids), in its order.</param>
    public StickCentreCorrection(IEnumerable<Guid> sources, int axisMin, int axisMax)
    {
        _sources = [.. sources];
        _middle = (axisMin + axisMax) / 2.0;
        _half = Math.Max(1, (axisMax - axisMin) / 2.0);
        for (var i = 0; i < _entries.Length; i++)
            _entries[i].Source = -1;
    }

    /// <summary>A stick is being corrected now: the loop must come back every period, also when the stick rests.</summary>
    public bool Active { get; private set; }

    /// <summary>The current centres. True when a correction changed.</summary>
    public bool Refresh(long now)
    {
        // (a resting loop comes by only every 100 ms: the first step after that is no bigger than the others)
        var seconds = _last == 0 ? 0 : Math.Min(0.02, (now - _last) / (double)Stopwatch.Frequency);
        _last = now;
        var tryOpen = now >= _nextOpen;
        if (tryOpen)
            _nextOpen = now + (long)(OpenEverySeconds * Stopwatch.Frequency);
        Active = false;
        var any = false;
        for (var i = 0; i < _shares.Length; i++)
        {
            ref var entry = ref _entries[i];
            entry.Changed = false;
            if (!entry.Open && !(tryOpen && (entry.Open = _shares[i].Open())))
                continue;
            double x = 0, y = 0, hold = 0;
            if (_shares[i].TryRead(out var device, out var cx, out var cy, out var tolerance))
            {
                var source = Array.IndexOf(_sources, device);
                if (source >= 0)
                {
                    (entry.Source, x, y, hold) = (source, cx, cy, tolerance);
                    Active = true;
                }
            }

            if (entry.Source < 0)
                continue;
            var step = TravelPerSecond * seconds;
            var (nx, ny, nh) = (Toward(entry.X, x, step), Toward(entry.Y, y, step), Toward(entry.Hold, hold, step));
            entry.Changed = nx != entry.X || ny != entry.Y || nh != entry.Hold;
            (entry.X, entry.Y, entry.Hold) = (nx, ny, nh);
            any |= entry.Changed;
            Active |= nx != 0 || ny != 0 || nh != 0;
        }

        return any;
    }

    /// <summary>This device's correction changed with the last <see cref="Refresh"/>.</summary>
    public bool Changed(int source) =>
        (_entries[0].Changed && _entries[0].Source == source) || (_entries[1].Changed && _entries[1].Source == source);

    /// <summary>The device's state as the game should see it (the same span without a correction).</summary>
    public ReadOnlySpan<byte> Apply(int source, ReadOnlySpan<byte> state)
    {
        for (var i = 0; i < _entries.Length; i++)
        {
            ref var entry = ref _entries[i];
            if (entry.Source != source || (entry.X == 0 && entry.Y == 0 && entry.Hold == 0))
                continue;
            state[..ForwardingTable.StateSize].CopyTo(_state);
            Axis(0, entry.X, entry.Hold);
            // Pedals have one axis; a stick has both.
            if (i == 0)
                Axis(1, entry.Y, entry.Hold);
            return _state;
        }

        return state;
    }

    public void Dispose()
    {
        foreach (var share in _shares)
            share.Dispose();
    }

    private void Axis(int axis, double centre, double hold)
    {
        var at = _state.AsSpan(axis * 4, 4);
        var position = (BinaryPrimitives.ReadInt32LittleEndian(at) - _middle) / _half;
        BinaryPrimitives.WriteInt32LittleEndian(at, (int)Math.Round(_middle + _half * StickCentreShare.Correct(position, centre, hold)));
    }

    private static double Toward(double from, double to, double step) =>
        Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
}
