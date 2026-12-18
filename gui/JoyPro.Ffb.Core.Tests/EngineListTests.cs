using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using JoyPro.Ffb.Core.Graph;
using JoyPro.Ffb.Core.Host;
using Xunit;

namespace JoyPro.Ffb.Core.Tests;

/// <summary>The engine (its own program) validates names with lists of its own: they must be the same as here.</summary>
public partial class EngineListTests
{
    [GeneratedRegex("new EffectSpec\\(\"(?<name>[^\"]+)\", \"(?<title>[^\"]+)\", \"(?<group>[^\"]+)\", (?<on>true|false)\\)")]
    private static partial Regex Effect();

    private static string EngineSource([CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "engine", "EngineFfbTelemetry.cs"));

    [Fact]
    public void Effects_AreTheSameInTheEngine() =>
        Assert.Equal(
            FfbEffectNames.Catalogue.Select(e => (e.Name, e.Title, e.Group, e.Default)),
            Effect().Matches(EngineSource()).Select(m => (m.Groups["name"].Value, m.Groups["title"].Value, m.Groups["group"].Value, m.Groups["on"].Value == "true")));

    [Fact]
    public void GamesAndControlFeels_AreTheSameInTheEngine()
    {
        var source = EngineSource();
        Assert.All(TelemetryGame.All, g => Assert.Matches("(new GameSpec \\{ Id = |FromRecording\\()\"" + g.Id + "\"", source));
        Assert.Contains("Feels = { " + string.Join(", ", AircraftFfbSettings.Feels.Select(f => '"' + f.Name + '"')) + " }", source);
    }
}
