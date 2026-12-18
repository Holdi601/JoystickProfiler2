using System.Text.Json;
using JoyPro.Ffb.Core.Telemetry;
using Xunit;

namespace JoyPro.Ffb.Core.Tests;

/// <summary>Every aircraft of JoyPro's cockpit database that flies in a game with telemetry force feedback has its own
/// entry in the force feedback's aircraft list (control feel, speeds, rotor), found by the name the game sends.</summary>
public class AircraftCoverageTests
{
    private static readonly string[] Games = ["DCS", "IL2", "IL2Game", "IL2Korea", "WarThunder", "MSFS2020", "MSFS2024", "XPlane11", "XPlane12", "FalconBMS"];

    internal static string Folder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "EngineOnly_Runtime", "DB", "Cockpits");
            if (Directory.Exists(candidate))
                return candidate;
        }

        throw new DirectoryNotFoundException("EngineOnly_Runtime/DB/Cockpits");
    }

    internal static IEnumerable<(string Aircraft, string Variant, string Game, string Plane, string Category, string[] Names)> Flown()
    {
        foreach (var file in Directory.GetFiles(Folder(), "*.json"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("aircraft", out var list))
                continue;
            foreach (var aircraft in list.EnumerateArray())
            {
                var category = aircraft.TryGetProperty("category", out var c) ? c.GetString() ?? "" : "";
                var names = new List<string> { aircraft.GetProperty("name").GetString() ?? "" };
                if (aircraft.TryGetProperty("aliases", out var aliases))
                    names.AddRange(aliases.EnumerateArray().Select(a => a.GetString() ?? ""));
                if (!aircraft.TryGetProperty("variants", out var variants))
                    continue;
                foreach (var variant in variants.EnumerateArray())
                {
                    var variantNames = new List<string>(names) { variant.GetProperty("name").GetString() ?? "" };
                    if (variant.TryGetProperty("aliases", out var va))
                        variantNames.AddRange(va.EnumerateArray().Select(a => a.GetString() ?? ""));
                    if (!variant.TryGetProperty("games", out var games))
                        continue;
                    foreach (var game in games.EnumerateArray())
                    {
                        var id = game.GetProperty("game").GetString() ?? "";
                        if (!Games.Contains(id))
                            continue;
                        var plane = game.TryGetProperty("plane", out var p) ? p.GetString() ?? "" : "";
                        yield return (aircraft.GetProperty("name").GetString() ?? "", variant.GetProperty("name").GetString() ?? "", id, plane, category, variantNames.ToArray());
                    }
                }
            }
        }
    }

    [Fact]
    public void EveryAircraftOfTheCockpitDatabase_HasAForceFeedbackEntry()
    {
        var missing = new SortedSet<string>();
        foreach (var (aircraft, variant, game, plane, _, names) in Flown())
        {
            // The name the game sends where the database knows it, else the variant's names.
            var found = plane.Length > 0 ? AircraftFeelCatalogue.Find(plane) : names.Select(AircraftFeelCatalogue.Find).FirstOrDefault(f => f is not null);
            if (found is null)
                missing.Add(game + ": " + (plane.Length > 0 ? plane : variant) + " (" + aircraft + ")");
        }

        Assert.True(missing.Count == 0, missing.Count + " without an entry:\n" + string.Join("\n", missing));
    }

    // DCS: the modules JoyPro knows binds of (DB/DCS/<module>.html); MSFS: the aircraft found in the sims' packages.
    [Fact]
    public void EveryDcsModuleAndMsfsAircraft_HasAForceFeedbackEntry()
    {
        var db = Path.GetDirectoryName(Folder())!;
        var names = Directory.GetFiles(Path.Combine(db, "DCS"), "*.html")
            .Select(Path.GetFileNameWithoutExtension)
            .Select(n => n!.EndsWith("_easy", StringComparison.Ordinal) ? n[..^5] : n)
            .Select(n => "DCS: " + n)
            .ToList();
        foreach (var sim in new[] { "MSFS2020", "MSFS2024" })
        {
            foreach (var line in File.ReadLines(Path.Combine(db, sim, "aircraft.tsv")).Where(l => l.Length > 0 && l[0] != '#'))
            {
                var cells = line.Split('\t');
                names.Add(sim + ": " + (cells.Length > 1 && cells[1].Length > 0 ? cells[1] : cells[0]));
            }
        }

        var missing = names.Distinct().Where(n => !NotAircraft.Any(n.Contains) && AircraftFeelCatalogue.Find(n[(n.IndexOf(':') + 2)..]) is null).Order().ToList();
        Assert.True(missing.Count == 0, missing.Count + " without an entry:\n" + string.Join("\n", missing));
    }

    // Bind files of DCS that belong to no aircraft (cameras, menus, voice chat, a GPS), and MSFS 2024 packages whose
    // aircraft is not clear from the package name (the sim tells their engine, weight and speeds itself).
    private static readonly string[] NotAircraft =
    [
        "CombinedArms", "Combined Arms", "Supercarrier", "Spectator", "Common", "CameraFree", "CameraObject", "CameraRoom", "CommandMenu",
        "DCS: Default", "ground_unit", "QuadMenu", "RadioVoIP", "UiLayer", "VoiceChat", "NS430", "S12G", "Dracox", "Flydoo"
    ];

    [Fact]
    public void Helicopters_AreHelicopters_AndJetsAreJets()
    {
        var wrong = new SortedSet<string>();
        foreach (var (aircraft, variant, game, plane, category, names) in Flown())
        {
            var found = plane.Length > 0 ? AircraftFeelCatalogue.Find(plane) : names.Select(AircraftFeelCatalogue.Find).FirstOrDefault(f => f is not null);
            if (found is null)
                continue;
            if ((category == "helicopter") != (found.Feel == ControlFeel.Helicopter))
                wrong.Add(game + ": " + (plane.Length > 0 ? plane : variant) + " is " + category + ", listed as " + found.Feel);
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
