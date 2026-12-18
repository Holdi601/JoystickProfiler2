using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Host;
using JoyPro.Ffb.Core.Input;
using JoyPro.Ffb.Core.Output;
using JoyPro.Ffb.Core.Runtime;
using JoyPro.Ffb.Core.Telemetry;
using JoyPro.TelemetrySessions;
using Xunit;

namespace JoyPro.Ffb.Core.Tests;

/// <summary>A recorded flight on the stick without its game, and keys as pause button.</summary>
public sealed class SessionPlaybackTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("jp-replay").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    // 10 s in a Huey, half a minute of menu, 5 s more.
    private string Flight(string game = TelemetryGame.Dcs, string name = "my flight.jptel")
    {
        var path = Path.Combine(_folder, name);
        using var writer = new TelemetrySessionWriter(path, new Dictionary<string, string> { ["game"] = game });
        writer.Event(0, "aircraft", "UH-1H");
        for (var i = 0; i < 450; i++)
        {
            var t = i / 10.0;
            if (t is >= 10 and < 40)
                continue;
            writer.Frame(t, new Dictionary<string, double>
            {
                ["dcs.ias"] = 45, ["dcs.vv"] = 0, ["dcs.agl"] = 100, ["dcs.rpm_l"] = 95, ["dcs.in_air"] = 1, ["dcs.g"] = 1
            });
        }

        writer.Finish("test", DateTime.UtcNow);
        return path;
    }

    private static double Play(FfbSessionPlayback replay, ManualClock clock, Action? each = null)
    {
        var begin = clock.Now;
        while (!replay.Ended && clock.Now - begin < 120)
        {
            replay.Tick();
            each?.Invoke();
            clock.Advance(0.02);
        }

        return clock.Now - begin;
    }

    [Fact]
    public void RecordedFlight_PlaysTheEffectsOfItsAircraft_AndShortensThePause()
    {
        var clock = new ManualClock();
        var backend = new MockFfbBackend();
        using var replay = new FfbSessionPlayback(Flight(), new TelemetryFfbConfig(), "", backend, clock);
        Assert.Equal(TelemetryGame.Dcs, replay.Game.Id);
        Assert.Equal("UH-1H", replay.Aircraft);
        var shaken = 0;
        var seconds = Play(replay, clock, () => shaken += backend.LastCommands.Any(c => c.Tag == "rotor" && c.Magnitude > 0) ? 1 : 0);
        Assert.True(replay.Ended);
        Assert.InRange(seconds, 15, 18);            // 15 s of flight and one second of the menu
        Assert.True(shaken > 300, "ticks with a force: " + shaken);
        Assert.InRange(replay.Position, 44, 45);
    }

    [Fact]
    public void RecordedFlight_FollowsTheSettingsOfTheGame()
    {
        var config = new TelemetryFfbConfig { Strength = 0 };
        var backend = new MockFfbBackend();
        var clock = new ManualClock();
        using var replay = new FfbSessionPlayback(Flight(), config, "", backend, clock);
        Play(replay, clock, () => Assert.DoesNotContain(backend.LastCommands, c => c.Magnitude > 0));
    }

    [Fact]
    public void WrongRecordings_AreRefused()
    {
        Assert.Throws<InvalidDataException>(() => new FfbSessionPlayback(Flight("NoSuchGame"), new TelemetryFfbConfig(), "", new MockFfbBackend(), new ManualClock()));
        var empty = Path.Combine(_folder, "empty.jptel");
        using (var writer = new TelemetrySessionWriter(empty, new Dictionary<string, string> { ["game"] = TelemetryGame.Dcs }))
            writer.Finish("test", DateTime.UtcNow);
        Assert.Throws<InvalidDataException>(() => new FfbSessionPlayback(empty, new TelemetryFfbConfig(), "", new MockFfbBackend(), new ManualClock()));
        File.Delete(empty);             // not held open
    }

    [Theory]
    [InlineData("F9", 0x78)]
    [InlineData("f24", 0x87)]
    [InlineData("D0", 0x30)]
    [InlineData("NumPad5", 0x65)]
    [InlineData("RCtrl", 0xA3)]
    [InlineData("D", 0x44)]
    public void Keys_AreInputsToo(string name, int key)
    {
        var input = FfbInputRef.Parse(name);
        Assert.Equal((FfbInputKind.Key, key), (input.Kind, input.Index));
        Assert.Equal(name, input.ToString(), ignoreCase: true);
        Assert.True(FfbInputRef.Parse("JOYKEY").IsNone);
    }
}
