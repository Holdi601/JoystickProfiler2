using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// The game -> aircraft -> seat trees (Models/GameTreeItems.cs, docs/setup-wizard.md#seats) and the plan page of the
// wizard (2.7.6 owner list 5-9, 11, 15-17): one entry per aircraft with its seats below it, the AI menu never shown,
// tri-state ticks with a per-seat priority that survives ticking the whole game, the plan's coverage of every picked game,
// "How JoyPro did it" without the self-evident lines, the game's own names in the review, "Cover more", toggle or
// separate buttons and the original pictures.
[SupportedOSPlatform("windows")]
public sealed class GameTreeTests
{
    private static readonly string[] Mi24 = ["Mi-24P_pilot", "Mi-24P_operator", "Mi-24P_Gunner", "Mi-24P_AimingStation", "Mi-24P_AI_Menu"];

    [Fact]
    public void Grouping_OneAircraftWithItsSeats_TheAiMenuHidden()
    {
        List<SeatGroups.Group> groups = SeatGroups.GroupAll(Mi24.Select(k => new SeatGroups.Entry(k, "DCS", "Mi-24P"))
            .Concat([
                new SeatGroups.Entry("F-15E", "DCS", "F-15E Strike Eagle (pilot)"),
                new SeatGroups.Entry("F-15E_WSO", "DCS", "F-15E Strike Eagle"),
                new SeatGroups.Entry("F-16C_50", "DCS", "F-16C bl.50")
            ]));
        SeatGroups.Group mi24 = groups.Single(g => g.Key == "Mi-24P");
        Assert.Equal(4, mi24.Visible.Count());
        Assert.Equal("Pilot", mi24.Visible.First().Title);
        Assert.True(mi24.Members.Single(m => m.Key == "Mi-24P_AI_Menu").Pseudo);
        SeatGroups.Group f15 = groups.Single(g => g.Key == "F-15E");
        Assert.Equal("F-15E Strike Eagle", f15.Name);
        Assert.Equal(2, f15.Visible.Count());
        Assert.False(groups.Single(g => g.Key == "F-16C_50").HasSeats);
        // Without the module list (a plan read from a file, the filters): by the key without its seat.
        Assert.Single(SeatGroups.GroupByKey(Mi24.Select(k => new KeyValuePair<string, string>(k, "DCS"))));
        Assert.True(SeatGroups.IsCrewSeat("F-14_RIO"));
        Assert.False(SeatGroups.IsCrewSeat("F-14"));
        Assert.True(SeatGroups.IsPseudoSeat("C-130J_UI"));
    }

    [Fact]
    public async Task Priorities_TreeTicks_SeatPrioritySurvivesTheWholeGame()
    {
        TreeEngine engine = new();
        SetupWizardViewModel vm = Wizard(engine);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.True(vm.IsPrioritiesStep, vm.Status);
        GameTreeNode dcs = vm.PriorityTree.Roots.Single(r => r.Game == "DCS");
        GameTreeNode mi24 = dcs.Children.Single(c => c.Key == "Mi-24P");
        // One Mi-24P (its four seats below it), never the AI menu; Elite is one entry for the whole game.
        Assert.Single(dcs.Children, c => c.Title.StartsWith("Mi-24P", StringComparison.Ordinal));
        Assert.Equal(4, mi24.Children.Count);
        Assert.DoesNotContain(vm.PriorityTree.AllNodes(), n => n.Key.Contains("AI_Menu", StringComparison.Ordinal));
        Assert.True(vm.PriorityTree.Roots.Single(r => r.Game == "EliteDangerous").IsLeaf);

        // The F-16 first, the Mi-24P pilot second, then the rest of DCS as a whole: the F-16 and the pilot keep their rows.
        vm.PriorityTree.AllNodes().Single(n => n.Key == "F-16C_50").IsChecked = true;
        mi24.Children.Single(c => c.Key == "Mi-24P_pilot").IsChecked = true;
        Assert.Null(mi24.IsChecked);
        dcs.IsChecked = true;
        Assert.Equal("F-16C_50>Mi-24P_pilot>A-10C II|Mi-24P_operator|Mi-24P_Gunner|Mi-24P_AimingStation", vm.PriorityArgument());
        Assert.Equal("Priority 2", mi24.Children.Single(c => c.Key == "Mi-24P_pilot").Badge);
        Assert.True(dcs.IsChecked);

        // A seat unticked inside the ticked game stays out; ticked again it is back in the game's row.
        GameTreeNode gunner = mi24.Children.Single(c => c.Key == "Mi-24P_Gunner");
        gunner.IsChecked = false;
        Assert.DoesNotContain("Mi-24P_Gunner", vm.PriorityArgument(), StringComparison.Ordinal);
        Assert.Null(dcs.IsChecked);
        gunner.IsChecked = true;
        Assert.Contains("Mi-24P_Gunner", vm.PriorityArgument(), StringComparison.Ordinal);

        // A half-ticked parent clicked: all of it (the check box itself would untick it).
        gunner.IsChecked = false;
        dcs.IsChecked = false;
        Assert.Contains("Mi-24P_Gunner", vm.PriorityArgument(), StringComparison.Ordinal);

        // The search keeps the branches with a match and opens them.
        vm.AircraftFilter = "gunner";
        Assert.True(mi24.IsVisible && mi24.IsExpanded && gunner.IsVisible);
        Assert.False(vm.PriorityTree.AllNodes().Single(n => n.Key == "F-16C_50").IsVisible);
        vm.AircraftFilter = string.Empty;

        // Untick the game: everything of DCS leaves the list.
        dcs.IsChecked = false;
        Assert.Equal(string.Empty, vm.PriorityArgument());
    }

    [Fact]
    public async Task PlanPage_EveryPickedGame_UsefulNotes_CoverMore_ActionStyles()
    {
        TreeEngine engine = new() { EliteHasNothing = true };
        SetupWizardViewModel vm = Wizard(engine);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        vm.AddPriority("F-16C_50");
        vm.AddPriority("group:DCS|Mi-24P");
        vm.ActionStyleRows.Single(r => r.Function == "gear").Selected = vm.ActionStyleChoices.Single(c => c.Id == "toggle");
        await vm.NextCommand.ExecuteAsync(null);
        Assert.True(vm.HasPlan, vm.Status);
        List<string> plan = engine.Calls.Last(c => c.Take(2).SequenceEqual(["setup", "plan"]));
        Assert.Equal("gear=toggle", After(plan, "--action-style-for"));
        Assert.DoesNotContain("--action-style", plan);

        // Every picked game: Elite has nothing in the plan and says why.
        GameTreeNode elite = vm.CoverageTree.Roots.Single(r => r.Game == "EliteDangerous");
        Assert.Equal("nothing laid out", elite.Badge);
        Assert.True(vm.HasGamesNotLaidOut);
        GameTreeNode dcs = vm.CoverageTree.Roots.Single(r => r.Game == "DCS");
        GameTreeNode mi24 = dcs.Children.Single(c => c.Key == "Mi-24P");
        Assert.Equal(4, mi24.Children.Count);
        Assert.Equal(100.0 * (10 + 4) / (10 + 5), mi24.Essentials, 3);

        // How JoyPro did it: no counts, no internal sources, no "no pitch / roll" for a seat that flies nothing.
        List<string> all = vm.NotesTree.AllNodes().SelectMany(n => n.Lines.Select(l => l.Text)).ToList();
        Assert.DoesNotContain(all, l => l.Contains("new relations for", StringComparison.Ordinal) || l.Contains("Function map", StringComparison.Ordinal) ||
                                        l.Contains("AI_Menu", StringComparison.Ordinal) || l.Contains("Mi-24P_operator", StringComparison.Ordinal));
        Assert.Contains(all, l => l.StartsWith("Did not fit: ", StringComparison.Ordinal));
        Assert.False(SetupWizardViewModel.IsUsefulNote("Mi-24P_AI_Menu: JoyPro's function catalog has no pitch / roll for it yet, so the plan cannot put the flight controls on your devices. Set them in the game."));
        Assert.True(SetupWizardViewModel.IsUsefulNote("F-16C_50: JoyPro's function catalog has no pitch / roll for it yet, so the plan cannot put the flight controls on your devices. Set them in the game."));

        // Cover more: the engine's coverage per number of modifiers; "Use this" makes the plan again with it.
        Assert.True(vm.CoverageKnown);
        SetupCoverageChoice two = vm.CoverageChoices.Single(c => c.Count == 2);
        Assert.Equal(98, two.Essentials, 3);
        await two.UseCommand!.ExecuteAsync(null);
        List<string> again = engine.Calls.Last(c => c.Take(2).SequenceEqual(["setup", "plan"]));
        Assert.Equal("2", After(again, "--modifiers"));
        Assert.Contains("--use-all-modifiers", again);
        // (fix 2.7.6) "the plan now" follows the plan in use: the row of the modifiers it really has, no "Use this" there.
        int used = vm.Plan!.Modifiers.Count(m => !m.Switch);
        Assert.All(vm.CoverageChoices, c => Assert.Equal(c.Count == used, c.IsCurrent));
        Assert.Contains(vm.CoverageChoices, c => c.IsCurrent && !c.CanUse);

        // (fix 2.7.7) A tie (every row 100 %, "Use this" with 1 to 3 makes the plan with none): "the plan now" is on
        // exactly one row, the one of the modifiers the plan really uses, not also on "1 modifier".
        engine.Tie = true;
        await vm.CoverageChoices.Single(c => c.Count == 0).UseCommand!.ExecuteAsync(null);
        int usedTie = vm.Plan!.Modifiers.Count(m => !m.Switch);
        Assert.Contains(vm.CoverageChoices, c => c.Count != usedTie && c.PlanWith == usedTie);
        SetupCoverageChoice now = Assert.Single(vm.CoverageChoices, c => c.IsCurrent);
        Assert.Equal(usedTie, now.Count);
        Assert.Equal(0, SetupWizardViewModel.PlanNowRow([(0, 0), (1, 0), (2, 0), (3, 0)], 0));
        Assert.Equal(1, SetupWizardViewModel.PlanNowRow([(1, 1), (2, 1), (3, 1)], 1));
        Assert.Equal(2, SetupWizardViewModel.PlanNowRow([(0, 0), (2, 4), (3, 4)], 4));
    }

    [Fact]
    public void CoverageJson_IsReadInEitherShape()
    {
        string flat = "{\"Coverage\":[{\"Game\":\"DCS\",\"Plane\":\"F-16C_50\",\"Modifiers\":0,\"Essentials\":90,\"All\":70},{\"Game\":\"DCS\",\"Plane\":\"F-16C_50\",\"Modifiers\":1,\"Essentials\":97,\"All\":80}," +
                      "{\"Game\":\"DCS\",\"Plane\":\"A-10C\",\"Modifiers\":0,\"Essentials\":50,\"All\":40}]}";
        Dictionary<int, (double Essentials, double All)> mine = SetupWizardViewModel.ReadCoverage(flat, ["F-16C_50"]);
        Assert.Equal(97, mine[1].Essentials);
        string nested = "{\"Games\":[{\"Game\":\"DCS\",\"Aircraft\":[{\"Plane\":\"F-16C_50\",\"ByModifiers\":[{\"Modifiers\":2,\"Essentials\":99,\"All\":85}]}]}]}";
        Assert.Equal(99, SetupWizardViewModel.ReadCoverage(nested, ["F-16C_50"])[2].Essentials);
        Assert.Empty(SetupWizardViewModel.ReadCoverage("not json", []));
    }

    [Fact]
    public async Task Review_GameNamesForOneAircraft_RelationNamesForAll_AndTheOriginalPicture()
    {
        TreeEngine engine = new();
        SetupWizardViewModel vm = Wizard(engine);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        vm.AddPriority("F-16C_50");
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        Assert.True(vm.IsReviewStep);
        Assert.Equal("F-16C_50", vm.SelectedReviewAircraft!.Id);
        // The aircraft as a tree: picking the Mi-24P picks its pilot seat.
        GameTreeNode mi24 = vm.ReviewAircraftTree.AllNodes().Single(n => n.Key == "Mi-24P" && n.HasChildren);
        vm.ReviewAircraftTree.SelectedNode = mi24;
        Assert.Equal("Mi-24P_pilot", vm.SelectedReviewAircraft!.Id);
        vm.SelectedReviewAircraft = vm.ReviewAircraft.Single(a => a.Id == "F-16C_50");
        SetupReviewRow gear = vm.ReviewRows.Single(r => r.Relation.Function == "gear_up");
        Assert.Equal("Landing Gear Up", gear.Name);
        Assert.Equal("Raises the landing gear", gear.Description);
        vm.SelectedReviewAircraft = vm.ReviewAircraft.Single(a => a.Id.Length == 0);
        Assert.Equal("Gear up", vm.ReviewRows.Single(r => r.Relation.Function == "gear_up").Name);

        // The original picture of the shown device: downloaded on the click (a local file here), the drawing stays.
        DevicePictureItem picture = Assert.IsType<DevicePictureItem>(vm.SelectedDevicePicture);
        Assert.True(picture.CanDownload, picture.StateText);
        string file = Path.Combine(engine.Work, "photo.png");
        File.WriteAllBytes(file, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        vm.DownloadPicture = (url, progress) =>
        {
            progress?.Report(1);
            return Task.FromResult(new DeviceImageCache.DownloadResult(file, string.Empty));
        };
        // (a picture needs Avalonia's renderer: on the render thread)
        AvaloniaRenderThread.Run(() =>
        {
            AvaloniaRenderThread.Wait(picture.DownloadCommand!.ExecuteAsync(null));
            Assert.True(picture.HasPicture, picture.Status);
            Assert.True(vm.ShowsReviewPicture);
            picture.ShowsDrawing = true;
            Assert.False(vm.ShowsReviewPicture);
        });
        // A model without a known photo: no button, the drawing stays, said in plain words.
        Assert.Contains(vm.DevicePictures, p => p.HasNoPhoto && !p.CanDownload);
    }

    // The planner's plan items (Relations[].Items: Plane = the folded aircraft, Seat = the seat's key): one aircraft picked
    // in the review shows the game's own name and what it does, per seat; "All aircraft" stays with the relation names.
    [Fact]
    public async Task Review_ReadsThePlannersItems_PerAircraftAndSeat()
    {
        TreeEngine engine = new() { WithItems = true };
        SetupWizardViewModel vm = Wizard(engine);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        vm.AddPriority("F-16C_50");
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        vm.SelectedReviewAircraft = vm.ReviewAircraft.Single(a => a.Id == "F-16C_50");
        SetupReviewRow gun = vm.ReviewRows.Single(r => r.Relation.Function == "gun");
        Assert.Equal("Gun Trigger - 2nd Stage", gun.Name);
        Assert.Equal("Fires the gun", gun.Description);
        Assert.True(gun.HasDescription);
        vm.SelectedReviewAircraft = vm.ReviewAircraft.Single(a => a.Id == "Mi-24P_pilot");
        Assert.Equal("Fire Weapon", vm.ReviewRows.Single(r => r.Relation.Function == "gun").Name);
        vm.SelectedReviewAircraft = vm.ReviewAircraft.Single(a => a.Id.Length == 0);
        Assert.Equal("Gun", vm.ReviewRows.Single(r => r.Relation.Function == "gun").Name);
        Assert.False(vm.ReviewRows.Single(r => r.Relation.Function == "gun").HasDescription);
    }

    // The original picture is only ever a photo of exactly the shown device's model: the downloader is asked for that
    // model's own photo addresses only, a photo recorded for another model is never offered, and a device whose id the
    // catalog does not have gets no download at all.
    [Fact]
    public async Task Pictures_OnlyTheExactModelsOwnPhotos()
    {
        TreeEngine engine = new();
        SetupWizardViewModel vm = Wizard(engine);
        vm.FindModel = id => id == "vkb-mcg"
            ? new JoyPro.DeviceReference.RefDevice
            {
                Id = id, Name = "VKB", OfficialHosts = ["vkb-sim.pro"],
                Photos =
                [
                    new JoyPro.DeviceReference.DevicePhoto { Model = "vkb-mcg", Url = "https://www.vkb-sim.pro/mcg.png", View = "main" },
                    new JoyPro.DeviceReference.DevicePhoto { Model = "vkb-scg", Url = "https://www.vkb-sim.pro/look-alike-scg.png", View = "front" }
                ]
            }
            : null;
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        await vm.NextCommand.ExecuteAsync(null);
        DevicePictureItem stick = vm.DevicePictures.Single(p => p.ModelId == "vkb-mcg");
        Assert.Equal(["https://www.vkb-sim.pro/mcg.png"], stick.Photos.Select(p => p.Url).ToArray());
        Assert.False(vm.DevicePictures.Single(p => p.ModelId == "unknown-throttle").CanDownload);
        List<string> asked = [];
        vm.DownloadPicture = (url, progress) =>
        {
            asked.Add(url);
            return Task.FromResult(new DeviceImageCache.DownloadResult(null, "offline"));
        };
        await stick.DownloadCommand!.ExecuteAsync(null);
        Assert.Equal(["https://www.vkb-sim.pro/mcg.png"], asked.ToArray());
        Assert.False(stick.HasPicture);
        Assert.True(stick.StatusIsError);
    }

    [Fact]
    public void Filter_SeatsUnderTheirAircraft_TheAiMenuTickedWithIt()
    {
        ListFilterViewModel filter = new("relations");
        List<FilterSubject> subjects =
        [
            new("Gun", ["DCS"], ["DCS|Mi-24P_pilot", "DCS|Mi-24P_operator"], "", false, false, "Gun"),
            new("AI menu", ["DCS"], ["DCS|Mi-24P_AI_Menu"], "", false, false, "AI menu"),
            new("Gear", ["DCS"], ["DCS|F-16C_50"], "", false, false, "Gear")
        ];
        filter.SetSubjects(subjects);
        FilterGameItem dcs = filter.Games.Single();
        // The labels are the readable aircraft names when another test (or a main window) has loaded them: this test is
        // about the seats, so it names the aircraft the way the shared name table does right now.
        static string Shown(string plane) => RelationListItem.AircraftNames.TryGetValue(plane, out string? name) && name.Length > 0 ? name : plane;
        Assert.Equal(new[] { Shown("F-16C_50"), Shown("Mi-24P") }.OrderBy(l => l, StringComparer.Ordinal).ToArray(), dcs.PlaneGroups.Select(g => g.Label).OrderBy(l => l, StringComparer.Ordinal).ToArray());
        FilterPlaneGroup mi24 = dcs.PlaneGroups.Single(g => g.Label == Shown("Mi-24P"));
        Assert.Equal(["Pilot", "Operator"], mi24.Seats.Select(s => s.Label).ToArray());
        Assert.Single(mi24.Hidden);
        mi24.IsChecked = true;
        Assert.Equal(["Gun", "AI menu"], subjects.Where(filter.Matches).Select(s => s.Name).ToArray());
        mi24.Seats[1].IsChecked = false;
        Assert.Null(mi24.IsChecked);
    }

    [Fact]
    public void SelectableTagTree_SeatsUnderTheirAircraft_TicksWriteTheList()
    {
        ObservableCollection<SelectableTagItem> items = [.. Mi24.Concat(["F-16C_50"]).Select(k => new SelectableTagItem(k))];
        SelectableTagTree tree = new(items);
        GameTreeNode mi24 = tree.Model.Roots.Single(r => r.HasChildren);
        Assert.Equal(4, mi24.Children.Count);
        mi24.IsChecked = true;
        Assert.All(items.Where(i => i.Value.StartsWith("Mi-24P", StringComparison.Ordinal)), i => Assert.True(i.IsSelected));
        Assert.False(items.Single(i => i.Value == "F-16C_50").IsSelected);
        items.Single(i => i.Value == "Mi-24P_Gunner").IsSelected = false;
        Assert.Null(mi24.IsChecked);
    }

    // ---- helpers ----

    private static SetupWizardViewModel Wizard(TreeEngine engine) =>
        new(engine.RunAsync, [new SetupGameChoice("DCS", "DCS World", true), new SetupGameChoice("EliteDangerous", "Elite Dangerous", true)], workFolder: engine.Work)
        {
            FindModel = id => id == "vkb-mcg" ? new JoyPro.DeviceReference.RefDevice { Id = id, Name = "VKB", OfficialHosts = ["vkb-sim.pro"], Photos = [new JoyPro.DeviceReference.DevicePhoto { Model = id, Url = "https://www.vkb-sim.pro/photo.png", View = "main" }] } : null
        };

    private static string After(List<string> args, string option)
    {
        int index = args.IndexOf(option);
        return index >= 0 && index + 1 < args.Count ? args[index + 1] : string.Empty;
    }

    // Answers like the engine: two devices, DCS with the F-16, the A-10C II and a Mi-24P with its seats and AI menu, and
    // Elite Dangerous as a game-wide entry; a small plan with the game's own names in its JSON.
    private sealed class TreeEngine
    {
        public string Work { get; } = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "game-tree-" + Guid.NewGuid().ToString("N"));

        public List<List<string>> Calls { get; } = [];

        public bool EliteHasNothing { get; set; }

        // Coverage as for a game the user's devices cover fully (ACE COMBAT 8): every row 100 %, more modifiers make
        // the plan with none (PlanWith 0).
        public bool Tie { get; set; }

        // The planner's per-aircraft items with the game's own names (C's plan JSON).
        public bool WithItems { get; set; }

        private const string Stick = "VKB Stick {1}";
        private const string Throttle = "Throttle {2}";

        public Task<EngineCommandResult?> RunAsync(IReadOnlyList<string> args, bool includeProfile, bool mutatesProfile, string label, bool quiet)
        {
            Calls.Add(args.ToList());
            string output = "{}";
            int exit = 0;
            string action = args.Count > 1 && args[0] == "setup" ? args[1] : args.FirstOrDefault() ?? string.Empty;
            switch (action)
            {
                case "devices":
                    List<SetupDevice> devices =
                    [
                        new() { Device = Stick, Model = "VKB", ModelId = "vkb-mcg", Kind = "stick", Hand = "right", Buttons = 30 },
                        new() { Device = Throttle, Model = "Throttle", ModelId = "unknown-throttle", Kind = "throttle", Hand = "left", Buttons = 30 }
                    ];
                    SetupRoles.Propose(devices);
                    output = MiniJson.Write(new Dictionary<string, object> { { "Devices", devices.Select(d => (object)SetupPlanJson.DeviceObject(d)).ToList() } }, false);
                    break;
                case "aircraft":
                    List<object> planes =
                    [
                        Plane("F-16C_50", "DCS", "F-16C", "F-16C bl.50"), Plane("A-10C II", "DCS", "A-10C_2", "A-10C II Tank Killer"),
                        .. Mi24.Select(k => Plane(k, "DCS", "Mi-24P", "Mi-24P")),
                        Plane("EliteDangerous", "EliteDangerous", "game:EliteDangerous", "Elite Dangerous")
                    ];
                    output = MiniJson.Write(new Dictionary<string, object> { { "Aircraft", planes } }, false);
                    break;
                case "plan":
                    string file = args[args.ToList().IndexOf("--out-plan") + 1];
                    int modifiers = int.Parse(After(args.ToList(), "--modifiers"), System.Globalization.CultureInfo.InvariantCulture);
                    File.WriteAllText(file, PlanJson(modifiers), new UTF8Encoding(false));
                    output = File.ReadAllText(file);
                    break;
                case "coverage" when Tie:
                    output = "{\"Overall\":[" + string.Join(",", Enumerable.Range(0, 4).Select(c => "{\"Count\":" + c + ",\"EssentialsPercent\":100,\"AllPercent\":100,\"PlanWith\":0}")) + "]}";
                    break;
                case "coverage":
                    output = "{\"Coverage\":[{\"Game\":\"DCS\",\"Plane\":\"F-16C_50\",\"Modifiers\":0,\"Essentials\":90,\"All\":70},{\"Game\":\"DCS\",\"Plane\":\"F-16C_50\",\"Modifiers\":1,\"Essentials\":95,\"All\":75}," +
                             "{\"Game\":\"DCS\",\"Plane\":\"F-16C_50\",\"Modifiers\":2,\"Essentials\":98,\"All\":80},{\"Game\":\"DCS\",\"Plane\":\"F-16C_50\",\"Modifiers\":3,\"Essentials\":99,\"All\":82}]}";
                    break;
                case "render":
                    output = "{\"Sheets\":[]}";
                    break;
                case "cockpits":
                    exit = 1;
                    output = string.Empty;
                    break;
            }
            return Task.FromResult<EngineCommandResult?>(new EngineCommandResult
            {
                ExitCode = exit, StandardOutput = output, StandardError = exit == 0 ? string.Empty : "Unknown command area: cockpits", Arguments = args.ToArray()
            });
        }

        private static object Plane(string key, string game, string module, string name) => new Dictionary<string, object>
        {
            { "Key", key }, { "Game", game }, { "ClassTitle", game == "DCS" ? "Fixed wing" : "Spaceships" }, { "Name", name }, { "Module", module }
        };

        private string PlanJson(int modifiers)
        {
            Directory.CreateDirectory(Work);
            List<SetupQuality> quality =
            [
                new() { Aircraft = "F-16C_50", Game = "DCS", Tier = 0, Placed = 8, Total = 10, EssentialPlaced = 4, EssentialTotal = 5 },
                new() { Aircraft = "A-10C II", Game = "DCS", Tier = -1, Placed = 5, Total = 10, EssentialPlaced = 5, EssentialTotal = 5 },
                new() { Aircraft = "Mi-24P_pilot", Game = "DCS", Tier = 1, Placed = 8, Total = 10, EssentialPlaced = 4, EssentialTotal = 5 },
                new() { Aircraft = "Mi-24P_operator", Game = "DCS", Tier = 1, Placed = 5, Total = 5, EssentialPlaced = 4, EssentialTotal = 4 },
                new() { Aircraft = "Mi-24P_Gunner", Game = "DCS", Tier = 1, Placed = 2, Total = 2, EssentialPlaced = 3, EssentialTotal = 3 },
                new() { Aircraft = "Mi-24P_AimingStation", Game = "DCS", Tier = 1, Placed = 3, Total = 3, EssentialPlaced = 3, EssentialTotal = 3 },
                new() { Aircraft = "Mi-24P_AI_Menu", Game = "DCS", Tier = -1, Placed = 3, Total = 7, EssentialPlaced = 0, EssentialTotal = 2 }
            ];
            if (!EliteHasNothing)
                quality.Add(new SetupQuality { Aircraft = "EliteDangerous", Game = "EliteDangerous", Tier = -1, Placed = 5, Total = 6, EssentialPlaced = 3, EssentialTotal = 3 });
            SetupPlan plan = new()
            {
                Games = ["DCS", "EliteDangerous"], ModifiersWanted = modifiers, Priorities = [["F-16C_50"]],
                Devices =
                [
                    new SetupDevice { Device = Stick, Model = "VKB", ModelId = "vkb-mcg", Kind = "stick", Role = SetupRoles.MainStick },
                    new SetupDevice { Device = Throttle, Model = "Throttle", ModelId = "unknown-throttle", Kind = "throttle", Role = SetupRoles.Throttle }
                ],
                Relations =
                [
                    new SetupPlanRelation { Name = "Gear up", Function = "gear_up", FunctionName = "Landing gear up", Aircraft = ["F-16C_50", "A-10C II"], Device = Stick, Input = "JOY_BTN5" },
                    new SetupPlanRelation { Name = "Gun", Function = "gun", FunctionName = "Gun", Aircraft = ["F-16C_50", "Mi-24P_pilot"], Device = Stick, Input = "JOY_BTN1" }
                ],
                NotPlaced = [new SetupNotPlaced { Relation = "TDC press", Function = "tdc_press", Aircraft = ["F-16C_50"], Essential = true, Importance = 3, Reason = "no room" }],
                Quality = quality,
                Notes =
                [
                    "735 new relations for 83 aircraft / games; 401 functions placed, 334 not placed, 0 of your binds kept.",
                    "Function map: 717 more actions the catalog does not list.",
                    "Placement 50 % toward the real aircraft: the same button for the same job in every aircraft."
                ],
                Warnings =
                [
                    "Mi-24P_operator: JoyPro's function catalog has no pitch / roll for it yet, so the plan cannot put the flight controls on your devices. Set them in the game.",
                    "Mi-24P_AI_Menu: JoyPro's function catalog has no pitch / roll for it yet, so the plan cannot put the flight controls on your devices. Set them in the game."
                ]
            };
            // The game's own names (the engine contract: GameTitle / GameDescription per item and aircraft).
            System.Text.Json.Nodes.JsonObject root = System.Text.Json.Nodes.JsonNode.Parse(SetupPlanJson.Write(plan, true))!.AsObject();
            System.Text.Json.Nodes.JsonObject gear = root["Relations"]!.AsArray().Select(r => r!.AsObject()).Single(r => (string?)r["Name"] == "Gear up");
            gear["Plane"] = "F-16C_50";
            gear["GameTitle"] = "Landing Gear Up";
            gear["GameDescription"] = "Raises the landing gear";
            if (WithItems)
            {
                System.Text.Json.Nodes.JsonObject gun = root["Relations"]!.AsArray().Select(r => r!.AsObject()).Single(r => (string?)r["Name"] == "Gun");
                gun["Items"] = new System.Text.Json.Nodes.JsonArray(
                    new System.Text.Json.Nodes.JsonObject { ["Game"] = "DCS", ["Plane"] = "F-16C_50", ["Seat"] = "", ["Function"] = "gun", ["RelationName"] = "Gun", ["GameTitle"] = "Gun Trigger - 2nd Stage", ["GameDescription"] = "Fires the gun" },
                    new System.Text.Json.Nodes.JsonObject { ["Game"] = "DCS", ["Plane"] = "Mi-24P", ["Seat"] = "Mi-24P_pilot", ["Function"] = "gun", ["RelationName"] = "Gun", ["GameTitle"] = "Fire Weapon", ["GameDescription"] = "" });
            }
            return root.ToJsonString();
        }
    }
}
