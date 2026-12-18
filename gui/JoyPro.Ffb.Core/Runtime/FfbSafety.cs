using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Input;
using JoyPro.Ffb.Core.Output;
using JoyPro.Ffb.Core.Telemetry;

namespace JoyPro.Ffb.Core.Runtime;

/// <summary>Notices a stick that swings back and forth by itself: springs and delays can feed each other until the stick
/// shakes hard. A pilot cannot move the stick that far that often.</summary>
public sealed class OscillationGuard
{
    /// <summary>How far the stick must travel between two turning points to count (of -1..1).</summary>
    public const double Swing = 0.2;

    public const double WindowSeconds = 1.5;

    /// <summary>Turning points within the window that trip the guard (12 in 1.5 s = 4 full swings a second).</summary>
    public const int Turns = 12;

    private readonly Queue<double> _turns = new();
    private double _extreme;
    private int _direction;
    private bool _primed;

    public void Reset()
    {
        _turns.Clear();
        _primed = false;
        _direction = 0;
    }

    /// <summary>True when the stick is swinging by itself.</summary>
    public bool Next(double position, double time)
    {
        if (!_primed)
        {
            _primed = true;
            _extreme = position;
            return false;
        }

        while (_turns.Count > 0 && time - _turns.Peek() > WindowSeconds)
            _turns.Dequeue();
        if (_direction == 0)
        {
            if (Math.Abs(position - _extreme) >= Swing)
            {
                _direction = Math.Sign(position - _extreme);
                _extreme = position;
            }

            return false;
        }

        if ((position - _extreme) * _direction > 0)
        {
            _extreme = position;
        }
        else if (Math.Abs(position - _extreme) >= Swing)
        {
            _direction = -_direction;
            _extreme = position;
            _turns.Enqueue(time);
        }

        return _turns.Count >= Turns;
    }
}

/// <summary>A button that pauses and resumes the forces.</summary>
public sealed record FfbPauseButton(string Device, FfbInputRef Input);

/// <summary>The game's telemetry plus "fx.&lt;effect&gt;": the user's strength of each effect.</summary>
internal sealed class StrengthKeys : ITelemetrySource
{
    public ITelemetrySource? Inner { get; set; }
    public IReadOnlyDictionary<string, double> Scales { get; set; } = new Dictionary<string, double>();

    public string Name => Inner?.Name ?? "";
    public IReadOnlyList<TelemetryDescriptor> Descriptors => Inner?.Descriptors ?? [];
    public TelemetryFrame? Latest => Inner?.Latest;
    public double? LastReceiveTime => Inner?.LastReceiveTime;

    public bool TryGet(string key, out double value)
    {
        if (key.StartsWith(FfbEffectNames.KeyPrefix, StringComparison.Ordinal))
        {
            value = FfbRuntime.StrengthOf(Scales, key[FfbEffectNames.KeyPrefix.Length..]);
            return true;
        }

        value = 0;
        return Inner is not null && Inner.TryGet(key, out value);
    }
}
