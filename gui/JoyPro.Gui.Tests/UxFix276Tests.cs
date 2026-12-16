using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// The new user's walk through the setup, judged as a brand-new user (uxfix 2.7.6): the binds question per aircraft,
// plain sentences for the plan's choices and the review's "not placed", the coverage verdict, the step bar of the last
// screen, the priority tree opening closed, the review's scope line and the Start page's device count without a profile.
public sealed class UxFix276Tests
{
    private static SetupWizardViewModel Wizard(SetupWizardViewModel.EngineRunner run) =>
        new(run, [new SetupGameChoice("DCS", "DCS World", true), new SetupGameChoice("EliteDangerous", "Elite Dangerous", true)],
            workFolder: Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "uxfix276-" + Guid.NewGuid().ToString("N")[..8]));

    private const string GamesJson =
        "{\"Games\":[{\"Game\":\"DCS\",\"Status\":\"game\",\"GameBinds\":57,\"GameBindsByAircraft\":{\"F-16C_50\":30,\"AH-64D_BLK_II_PLT\":12,\"AH-64D_BLK_II_CPG\":5,\"Mi-24P\":10}}," +
        "{\"Game\":\"EliteDangerous\",\"Status\":\"game\",\"GameBinds\":1,\"GameBindsByAircraft\":{\"EliteDangerous\":1}}]}";

    private const string AircraftJson =
        "{\"Aircraft\":[{\"Key\":\"F-16C_50\",\"Game\":\"DCS\",\"ClassTitle\":\"Fixed wing\",\"Name\":\"F-16C Block 50/52\",\"Module\":\"F-16C\",\"Seat\":false}," +
        "{\"Key\":\"AH-64D_BLK_II_PLT\",\"Game\":\"DCS\",\"ClassTitle\":\"Helicopters\",\"Name\":\"AH-64D Block II\",\"Module\":\"AH-64D\",\"Seat\":false}," +
        "{\"Key\":\"AH-64D_BLK_II_CPG\",\"Game\":\"DCS\",\"ClassTitle\":\"Helicopters\",\"Name\":\"AH-64D Block II, copilot/gunner (CPG)\",\"Module\":\"AH-64D\",\"Seat\":true}," +
        "{\"Key\":\"Mi-24P_pilot\",\"Game\":\"DCS\",\"ClassTitle\":\"Helicopters\",\"Name\":\"Mi-24P\",\"Module\":\"Mi-24P\",\"Seat\":false}," +
        "{\"Key\":\"Mi-24P_operator\",\"Game\":\"DCS\",\"ClassTitle\":\"Helicopters\",\"Name\":\"Mi-24P, operator (gunner)\",\"Module\":\"Mi-24P\",\"Seat\":true}," +
        "{\"Key\":\"A-10C_2\",\"Game\":\"DCS\",\"ClassTitle\":\"Fixed wing\",\"Name\":\"A-10C II\",\"Module\":\"A-10C_2\",\"Seat\":false}," +
        "{\"Key\":\"EliteDangerous\",\"Game\":\"EliteDangerous\",\"ClassTitle\":\"Space\",\"Name\":\"Elite Dangerous\",\"Module\":\"\",\"Seat\":false}]}";

    private sealed class FakeSetupEngine
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];

        public Task<EngineCommandResult?> RunAsync(IReadOnlyList<string> args, bool includeProfile, bool mutatesProfile, string label, bool quiet)
        {
            lock (Calls)
                Calls.Add(args.ToArray());
            string output = args.Count >= 2 && args[0] == "setup" ? args[1] switch
            {
                "games" => GamesJson,
                "aircraft" => AircraftJson,
                _ => string.Empty
            } : string.Empty;
            return Task.FromResult<EngineCommandResult?>(new EngineCommandResult { ExitCode = output.Length > 0 ? 0 : 1, StandardOutput = output, StandardError = string.Empty, Arguments = args.ToArray() });
        }
    }

    [Fact]
    public async Task BindsQuestion_PerAircraft_KeepIgnorePropose_ReachImportPlanAndWrite()
    {
        FakeSetupEngine engine = new();
        SetupWizardViewModel vm = Wizard(engine.RunAsync);
        await vm.LookAtGameBindsAsync();
        SetupGameChoice dcs = vm.Games.Single(g => g.GameId == "DCS");
        SetupGameChoice elite = vm.Games.Single(g => g.GameId == "EliteDangerous");
        // Natural counts: "57 binds", one bind in the singular.
        Assert.Equal("DCS World already has 57 binds of yours. What should JoyPro do with them?", dcs.OwnBindsText);
        Assert.Equal("Elite Dangerous already has 1 bind of yours. What should JoyPro do with it?", elite.OwnBindsText);
        Assert.DoesNotContain("number of binds", dcs.OwnBindsText, StringComparison.Ordinal);
        // DCS: one row per aircraft, seats folded (the AH-64D's pilot and gunner are one AH-64D), by the names a person reads.
        Assert.True(dcs.HasAircraftBinds);
        Assert.False(elite.HasAircraftBinds);
        Assert.Equal(["F-16C_50", "AH-64D_BLK_II", "Mi-24P"], dcs.AircraftBinds.Select(a => a.Key).ToArray());
        SetupAircraftBinds apache = dcs.AircraftBinds.Single(a => a.Key == "AH-64D_BLK_II");
        Assert.Equal(17, apache.Binds);
        Assert.Equal("AH-64D Block II", apache.Name);
        Assert.Equal(["AH-64D_BLK_II_PLT", "AH-64D_BLK_II_CPG"], apache.Folders.OrderByDescending(f => f).ToArray());
        Assert.Equal("17 binds", apache.BindsText);

        // Keep the F-16's binds (the game's answer), JoyPro's layout for the AH-64D, leave the Mi-24P out.
        apache.Choice = apache.ChoiceList.Single(c => c.Id == SetupGameChoice.Own);
        SetupAircraftBinds hind = dcs.AircraftBinds.Single(a => a.Key == "Mi-24P");
        hind.Choice = hind.ChoiceList.Single(c => c.Id == SetupGameChoice.Ignore);
        Assert.Contains("2 with their own answer", dcs.AircraftBindsHeader, StringComparison.Ordinal);
        Assert.Equal(["F-16C_50"], dcs.KeptAircraft()!.ToArray());
        Assert.True(dcs.TakesPart);
        Assert.True(dcs.LeavesAircraftOut);
        Assert.False(dcs.IncludesAircraft("Mi-24P"));
        Assert.True(dcs.IncludesAircraft("A-10C_2"));

        // Keep = the import of only that aircraft before the plan.
        List<(string Game, IReadOnlyList<string>? Planes)> imports = [];
        vm.ImportGame = (game, planes) =>
        {
            imports.Add((game, planes));
            return Task.FromResult(true);
        };
        elite.BindsChoice = SetupGameChoice.Own;
        Assert.True(await vm.PrepareStartAsync());
        Assert.Equal([("DCS", (IReadOnlyList<string>?)["F-16C_50"])], imports.Select(i => (i.Game, i.Planes)).ToList(), new ImportComparer());

        // Ignore = out of the plan (every seat of it) and out of the write; the others stay.
        await vm.MakePlanCommand.ExecuteAsync(null);
        IReadOnlyList<string> plan = engine.Calls.Last(c => c.Count > 1 && c[0] == "setup" && c[1] == "plan");
        int only = plan.ToList().IndexOf("--only-aircraft");
        Assert.True(only > 0, string.Join(" ", plan));
        string[] planned = plan[only + 1].Split(',');
        Assert.DoesNotContain("Mi-24P_pilot", planned);
        Assert.DoesNotContain("Mi-24P_operator", planned);
        Assert.Contains("F-16C_50", planned);
        Assert.Contains("AH-64D_BLK_II_CPG", planned);
        Assert.Contains("A-10C_2", planned);
        Assert.False(vm.WritesAircraft("DCS", "Mi-24P"));
        Assert.True(vm.WritesAircraft("DCS", "AH-64D_BLK_II_PLT"));
        Assert.True(vm.LeavesAircraftOutOf("DCS"));
        Assert.False(vm.LeavesAircraftOutOf("EliteDangerous"));

        // Ignore the game, but keep one aircraft: the game takes part with that aircraft only.
        SetupGameChoice again = new("DCS", "DCS World", true) { OwnBinds = 57 };
        again.SetAircraftBinds([("F-16C_50", "F-16C Block 50/52", 30), ("Mi-24P", "Mi-24P", 10)]);
        again.BindsChoice = SetupGameChoice.Ignore;
        Assert.False(again.TakesPart);
        again.AircraftBinds[0].Choice = again.AircraftBinds[0].ChoiceList.Single(c => c.Id == SetupGameChoice.Keep);
        Assert.True(again.TakesPart);
        Assert.True(again.IncludesAircraft("F-16C_50"));
        Assert.False(again.IncludesAircraft("A-10C_2"));
    }

    private sealed class ImportComparer : IEqualityComparer<(string Game, IReadOnlyList<string>? Planes)>
    {
        public bool Equals((string Game, IReadOnlyList<string>? Planes) x, (string Game, IReadOnlyList<string>? Planes) y) =>
            x.Game == y.Game && (x.Planes ?? []).SequenceEqual(y.Planes ?? []) && (x.Planes == null) == (y.Planes == null);

        public int GetHashCode((string Game, IReadOnlyList<string>? Planes) obj) => obj.Game.GetHashCode(StringComparison.Ordinal);
    }

    [Fact]
    public void PlanNotes_OneWayPerFunction_ArePlainSentences()
    {
        List<string> lines = SetupWizardViewModel.PlainVariantNotes(
        [
            "One way per function; Landing gear; separate buttons; a switch of your devices is labelled for it",
            "One way per function; Speed brake; separate buttons; there is room (148 buttons for 71 functions)",
            "One way per function; Speed brake; one toggle button; there is room (148 buttons for 71 functions)",
            "One way per function; Master arm; one toggle button; inputs are short (16 buttons for 71 functions of F-16C_50)",
            "Function map: 727 more actions the catalog does not list."
        ]);
        Assert.Equal(
        [
            "Landing gear: separate buttons for each way (up and down, in and out), because one of your switches is labelled for it.",
            "Speed brake: separate buttons for each way (up and down, in and out) where the aircraft has them, else one toggle button, because your devices have room for it (148 buttons for 71 functions).",
            "Master arm: one toggle button, because buttons are short (16 buttons for 71 functions of F-16C_50)."
        ], lines);
        Assert.All(lines, l => Assert.DoesNotContain("One way per function", l, StringComparison.Ordinal));
    }

    // (fix 2.7.6) The engine's own notes ("Speed brake: one toggle button; ...") are plain sentences too, and an aircraft
    // with another form is named: the plan never says "one toggle button" over the F-16's extend / retract pair.
    [Fact]
    public void PlanNotes_EngineFormat_NameTheAircraftWithAnotherForm()
    {
        List<string> lines = SetupWizardViewModel.PlainVariantNotes(
        [
            "Landing gear: one toggle button; inputs are short (16 buttons for 71 functions of F-16C_50)",
            "Speed brake: one toggle button; inputs are short (16 buttons for 71 functions of F-16C_50)",
            "Speed brake: separate buttons for F-16C_50, A-10C II +2; the game has no one-button command for it",
            "Modifier \"JoyPro Shift 1\" = Stick Button 10: a grip button JoyPro reserved as shift; 454 functions on its layer."
        ]);
        Assert.Equal(
        [
            "Landing gear: one toggle button, because buttons are short (16 buttons for 71 functions of F-16C_50).",
            "Speed brake: one toggle button, because buttons are short (16 buttons for 71 functions of F-16C_50).",
            "Speed brake for F-16C_50, A-10C II +2: separate buttons for each way (up and down, in and out), because the game has no one-button command for it."
        ], lines);
    }

    [Theory]
    [InlineData("no hat with the free press direction for its set (SLEW): a set goes together on one hat or not at all",
        "It belongs on one hat together with the other SLEW functions, and no hat had all of them free.")]
    [InlineData("every fitting input is taken by more important functions of F-16C_50 (best: VKB Gunfighter Button 5 = Weapon release)",
        "Every button that fits is already used by a more important function of F-16C_50 (the best one has Weapon release).")]
    [InlineData("no fitting axis (flight axes only take their own functions)", "No free axis for it: the flight axes keep their own functions.")]
    [InlineData("needs an MFD device", "It needs an MFD device (a frame with buttons around a screen).")]
    public void NotPlaced_ReasonsArePlain(string engine, string plain)
    {
        Assert.Equal(plain, SetupNotPlacedRow.ClearReason(engine));
        Assert.Equal(plain, new SetupNotPlacedRow(new SetupNotPlaced { Relation = "TDC press", Reason = engine }).Reason);
    }

    [Fact]
    public void StepBar_LastScreen_EveryStepDone_PriorityTree_OpensClosed()
    {
        SetupWizardViewModel vm = Wizard((_, _, _, _, _) => Task.FromResult<EngineCommandResult?>(null));
        vm.LoadPlan(new SetupPlan());
        vm.CurrentStep = 4;
        Assert.Single(vm.Steps, s => s.IsCurrent);
        vm.Applied = true;
        Assert.True(vm.ShowsFinishPanel);
        Assert.All(vm.Steps, s => Assert.True(s.IsDone && !s.IsCurrent));

        // The tree of DCS alone (60+ aircraft) opens closed; a single seat ticked opens the way to it.
        SetupWizardViewModel tree = Wizard((_, _, _, _, _) => Task.FromResult<EngineCommandResult?>(null));
        tree.SetAircraftForTests(Enumerable.Range(1, 20).Select(i => new SetupAircraftItem("Plane" + i, "DCS", "Fixed wing", "Plane " + i, "Plane" + i))
            .Concat([new SetupAircraftItem("Mi-24P_pilot", "DCS", "Helicopters", "Mi-24P", "Mi-24P"), new SetupAircraftItem("Mi-24P_operator", "DCS", "Helicopters", "Mi-24P, operator", "Mi-24P", Seat: true)]), "DCS");
        Assert.All(tree.PriorityTree.AllNodes().Where(n => n.HasChildren), n => Assert.False(n.IsExpanded));
        tree.AddPriority("Mi-24P_pilot");
        tree.OpenTickedPaths();
        GameTreeNode seat = tree.PriorityTree.AllNodes().First(n => n.IsLeaf && n.Key == "Mi-24P_pilot");
        Assert.All(seat.Ancestors(), n => Assert.True(n.IsExpanded, n.Title));
        Assert.Equal(seat.Ancestors().Count(), tree.PriorityTree.AllNodes().Count(n => n.IsExpanded));
    }

    // 'Own row' (crash reports of 2.7.9): taking the aircraft out of its row clears the list's selection at once.
    [Fact]
    public void OwnRow_KeepsTheAircraft_WhenTheListDropsItsSelection()
    {
        SetupWizardViewModel vm = Wizard((_, _, _, _, _) => Task.FromResult<EngineCommandResult?>(null));
        SetupTierItem tier = new();
        SetupAircraftItem hornet = new("FA-18C_hornet", "DCS", "Fixed wing", "F/A-18C", "FA-18C"), viper = new("F-16C_50", "DCS", "Fixed wing", "F-16C", "F-16C");
        tier.Aircraft.Add(hornet);
        tier.Aircraft.Add(viper);
        vm.Tiers.Add(tier);
        vm.SelectedTier = tier;
        vm.SelectedTierAircraft = viper;
        tier.Aircraft.CollectionChanged += (_, _) => vm.SelectedTierAircraft = null;

        vm.SplitFromRowCommand.Execute(null);

        Assert.Equal(2, vm.Tiers.Count);
        Assert.Equal([hornet], vm.Tiers[0].Aircraft);
        Assert.Equal([viper], vm.Tiers[1].Aircraft);
    }

    // An error of an older version, found at the start after an update, is not reported like a new one.
    [Fact]
    public void CrashNotice_OfAnOlderVersion_SaysWhichAndWhen()
    {
        MainWindowViewModel vm = new(new DcsDeviceCopiesTests.CopiesFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false);
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "crash-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        string old = Path.Combine(folder, "gui-old.txt"), now = Path.Combine(folder, "gui-now.txt");
        File.WriteAllText(old, "JoyPro2 crash report\nTime: 2026-12-08 21:14:05\nVersion: 2.7.9\n\nSystem.NullReferenceException");
        File.WriteAllText(now, "JoyPro2 crash report\nTime: 2026-12-16 10:00:00\nVersion: " + AppInfo.Version + "\n");

        Assert.Equal("JoyPro2 2.7.9 ran into an error on 2026-12-08 21:14. You have " + AppInfo.Version + " now, so it may be fixed. Report it if it happens again.", vm.CrashNotice([old]));
        Assert.Contains("Please report it", vm.CrashNotice([now]));
        Assert.Equal(string.Empty, vm.CrashNotice([]));
        Assert.StartsWith("JoyPro2 2.7.9 ran into an error on 2026-12-08 21:14.", vm.CrashReportStart(old));
        Assert.StartsWith("JoyPro2 ran into an error.", vm.CrashReportStart(null));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void CoverMore_LittleGain_IsSaidPlainly()
    {
        SetupWizardViewModel vm = Wizard((_, _, _, _, _) => Task.FromResult<EngineCommandResult?>(null));
        foreach ((int count, double essentials) in new[] { (0, 99.0), (1, 99.0), (2, 100.0), (3, 100.0) })
            vm.CoverageChoices.Add(new SetupCoverageChoice(count, essentials, 75, count == 0));
        vm.CoverageKnown = true;
        Assert.Equal("Your devices already fit almost everything; modifiers add little.", vm.CoverageVerdict);
        vm.CoverageChoices[3] = new SetupCoverageChoice(3, 96, 80, false);
        vm.CoverageChoices[0] = new SetupCoverageChoice(0, 80, 60, true);
        Assert.False(vm.HasCoverageVerdict);
        // (walkthrough 2.7.6) little gain at 80 % is no "fits almost everything"
        for (int i = 0; i < 4; i++)
            vm.CoverageChoices[i] = new SetupCoverageChoice(i, 80 + 0.5 * i, 60, i == 0);
        Assert.Equal("More modifiers would add little here.", vm.CoverageVerdict);
    }

    [Fact]
    public void CoverMore_Overall_GivesTheNumbersAndThePlanUseThisMakes()
    {
        Dictionary<int, int> with = [];
        Dictionary<int, (double Essentials, double All)> found = SetupWizardViewModel.ReadOverall(
            "{\"Overall\":[{\"Count\":0,\"PlanWith\":0,\"EssentialsPercent\":42.3,\"AllPercent\":12},{\"Count\":1,\"PlanWith\":0,\"EssentialsPercent\":42.3,\"AllPercent\":12},{\"Count\":2,\"PlanWith\":2,\"EssentialsPercent\":53.2,\"AllPercent\":18.4}]}", with);
        Assert.Equal(3, found.Count);
        Assert.Equal(53.2, found[2].Essentials);
        Assert.Equal(0, with[1]);
        Assert.True(found[1].Essentials <= found[2].Essentials);
        Assert.Equal(0, new SetupCoverageChoice(1, 42.3, 12, false, with[1]).PlanWith);
    }

    [Fact]
    public void Review_AllAircraft_SeveralRelationsOnOneAxis_SayWhomTheyAreFor()
    {
        SetupWizardViewModel vm = Wizard((_, _, _, _, _) => Task.FromResult<EngineCommandResult?>(null));
        vm.SetAircraftForTests(
        [
            new SetupAircraftItem("Mi-8MT", "DCS", "Helicopters", "Mi-8MTV2"), new SetupAircraftItem("UH-1H", "DCS", "Helicopters", "UH-1H"),
            new SetupAircraftItem("C-130J", "DCS", "Fixed wing", "C-130J"), new SetupAircraftItem("F-14", "DCS", "Fixed wing", "F-14B"),
            new SetupAircraftItem("A-10C", "DCS", "Fixed wing", "A-10C")
        ], "DCS");
        Assert.Equal("for helicopters", vm.ScopeOf(new SetupPlanRelation { Name = "Collective", Aircraft = ["Mi-8MT", "UH-1H"] }));
        Assert.Equal("for 1 aircraft without afterburner", vm.ScopeOf(new SetupPlanRelation { Name = "Throttle left (no afterburner)", Aircraft = ["A-10C"] }));
        Assert.Equal("for 2 aircraft", vm.ScopeOf(new SetupPlanRelation { Name = "Throttle left [C-130J, F-14]", Aircraft = ["C-130J", "F-14"] }));
        Assert.Equal("only for F-14B", vm.ScopeOf(new SetupPlanRelation { Name = "Throttle left [F-14]", Aircraft = ["F-14"] }));
    }

    // The Start page without a profile counts the connected devices the engine reports (the render's "0 devices
    // connected" came from its fake engine, which has none): the real engine with the setup fixture's devices.
    [Fact]
    public async Task StartPage_WithoutProfile_CountsTheConnectedDevices()
    {
        string? exe = SetupWizardWalkRenderTests.FindRepoFile(Path.Combine("engine", "bin", "x64", TestEngine.Configuration, "engine.exe"));
        string? devices = SetupWizardWalkRenderTests.FindRepoFile(Path.Combine("engine", "tests", "fixtures", "setupwizard", "devices.tsv"));
        if (exe == null || devices == null)
            return;
        string run = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "uxfix276-start-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            SandboxClient client = new(devices, Path.Combine(run, "sandbox"), Path.Combine(run, "data"));
            MainWindowViewModel vm = new(client, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = exe };
            Assert.False(vm.HasProfile);
            await vm.LoadDeviceCardsCommand.ExecuteAsync(null);
            Assert.True(vm.ConnectedDeviceCount >= 5, vm.StatusText + " | " + string.Join(" / ", client.Calls));
            vm.StopGameConfigWatcher();
        }
        finally
        {
            try
            {
                Directory.Delete(run, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    // The real engine in the write sandbox with a fresh data folder and the fixture's fake devices.
    private sealed class SandboxClient(string devices, string sandbox, string data) : IEngineCliClient
    {
        public List<string> Calls { get; } = [];

        public async Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(sandbox);
            Directory.CreateDirectory(data);
            lock (Calls)
                Calls.Add(string.Join(" ", arguments.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).Take(3)));
            ProcessStartInfo info = new(engineExePath) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string arg in arguments)
                info.ArgumentList.Add(arg);
            info.Environment["JOYPRO_FAKE_DEVICES"] = devices;
            info.Environment["JOYPRO_NO_INTERNET_PICTURES"] = "1";
            info.Environment["JOYPRO_TEST_SANDBOX"] = sandbox;
            info.Environment["JOYPRO_DATA_DIR"] = data;
            info.Environment["JOYPRO_TEST_IGNORE_RUNNING_GAMES"] = "1";
            info.Environment["JOYPRO_INSTALL_DETECTION"] = "off";
            using Process process = Process.Start(info)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            return new EngineCommandResult { ExitCode = process.ExitCode, StandardOutput = await output, StandardError = await error, Arguments = arguments.ToArray() };
        }
    }
}
