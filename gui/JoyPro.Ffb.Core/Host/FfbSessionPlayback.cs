using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Input;
using JoyPro.Ffb.Core.Output;
using JoyPro.Ffb.Core.Runtime;
using JoyPro.Ffb.Core.Telemetry;
using JoyPro.TelemetrySessions;

namespace JoyPro.Ffb.Core.Host;

/// <summary>Plays a recorded flight (docs/telemetry-recording.md, *.jptel) on the stick, with the settings of its game and
/// aircraft: the same effects, graph, strength and limits as in flight, without the game.</summary>
/// <remarks>The file is read along while it plays. Pauses of the recording (a menu, telemetry that stopped) are cut to
/// <see cref="LongestGapSeconds"/>.</remarks>
public sealed class FfbSessionPlayback : IFfbPlay
{
    public const double LongestGapSeconds = 1;

    private readonly TelemetrySessionReader _reader;
    private readonly AircraftTelemetryDeriver _deriver;
    private readonly FrameTelemetrySource _source;
    private readonly FfbRuntime _runtime;
    private readonly TelemetryFfbConfig _config;
    private readonly string _deviceKey;
    private readonly string? _graphFolder;
    private readonly IFfbClock _clock;
    private string? _aircraft;
    private string _graph = "\0";
    private double _start;
    private double _last;
    private bool _more;

    public FfbSessionPlayback(string path, TelemetryFfbConfig config, string deviceKey, IFfbBackend backend, IFfbClock clock,
        IFfbInputs? inputs = null, string? graphFolder = null)
    {
        (_config, _deviceKey, _graphFolder, _clock) = (config, deviceKey, graphFolder, clock);
        _reader = new TelemetrySessionReader(path);
        try
        {
            _more = NextFrame();
            if (!_more)
                throw new InvalidDataException("The recording has no telemetry.");
            Game = TelemetryGame.Find(_reader.Header.GetValueOrDefault("game", "")) ??
                   throw new InvalidDataException("JoyPro has no force feedback for the game of this recording.");
            _deriver = AircraftTelemetryDeriver.For(Game.Id);
        }
        catch (Exception)
        {
            _reader.Dispose();
            throw;
        }

        _aircraft ??= _reader.Header.GetValueOrDefault("info.aircraft");
        _last = _reader.Time;
        _start = clock.Now - _reader.Time;
        _source = new FrameTelemetrySource("Recording", AircraftTelemetry.Descriptors, clock);
        _runtime = new FfbRuntime(backend, clock, new FfbRuntimeOptions { TickRateHz = 50, EffectDurationSeconds = 0.3, StaleAfterSeconds = LongestGapSeconds + 0.5 })
        {
            Source = _source, Inputs = inputs
        };
        ApplyAircraft();
        _runtime.Enabled = true;
    }

    public TelemetryGame Game { get; }

    public string? Aircraft => _aircraft;

    public FfbRuntime Runtime => _runtime;

    /// <summary>Seconds since the begin of the recording.</summary>
    public double Position => _last;

    public bool Ended { get; private set; }

    public void Tick()
    {
        var now = _clock.Now;
        while (_more)
        {
            var time = _reader.Time;
            if (time - _last > LongestGapSeconds)
                _start -= time - _last - LongestGapSeconds;
            if (_start + time > now)
            {
                // The shift counts once: from here the gap is as long as it may be.
                _last = Math.Max(_last, time - LongestGapSeconds);
                break;
            }

            _last = time;
            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            for (var i = 0; i < _reader.Channels.Count; i++)
            {
                var value = _reader.Value(i);
                if (!double.IsNaN(value))
                    values[_reader.Channels[i].Key] = value;
            }

            _source.Publish(_deriver.Enrich(new TelemetryFrame(_start + time, values)));
            _more = NextFrame();
        }

        if (!_more && now > _start + _last + 0.5)
        {
            Ended = true;
            _runtime.Enabled = false;
            return;
        }

        _runtime.Tick();
        if (_runtime.State == FfbRuntimeState.Faulted)
            throw new InvalidOperationException(_runtime.LastError?.Message ?? "the device refused the effect");
        if (_runtime.State == FfbRuntimeState.SafetyStop)
            throw new InvalidOperationException("safety stop: the stick was swinging by itself");
    }

    public void Dispose()
    {
        _runtime.Enabled = false;
        _runtime.Dispose();
        _reader.Dispose();
    }

    private bool NextFrame()
    {
        while (_reader.Next())
        {
            if (_reader.Kind == TelemetrySessionReader.RecordKind.Frame)
                return true;
            if (_reader.Kind != TelemetrySessionReader.RecordKind.Event || _reader.EventKind != "aircraft")
                continue;
            _aircraft = _reader.EventText;
            if (_runtime is not null)
                ApplyAircraft();
        }

        return false;
    }

    private void ApplyAircraft()
    {
        _deriver.Aircraft = _aircraft;
        _deriver.FeelOverride = _config.FeelFor(Game.Id, _aircraft);
        _runtime.DeviceSettingsOverride = new FfbDeviceSettings(_config.GainFor(Game.Id, _aircraft), _config.MaxForce, _config.MaxVibration, _config.DeviceFor(_deviceKey).MinForce);
        _runtime.SoftStartSeconds = _config.SoftStartSeconds;
        _runtime.SafetyStop = _config.SafetyStop;
        _runtime.EffectScales = _config.EffectScales(Game.Id, _aircraft);
        _runtime.Centring = _config.Centring();
        var reference = _config.GraphFor(Game.Id, _aircraft);
        if (reference == _graph)
            return;
        _graph = reference;
        var enabled = _runtime.Enabled;
        _runtime.ReplaceGraph(TelemetryFfbHost.LoadGraph(reference, _graphFolder));
        _runtime.Enabled = enabled;
    }
}
