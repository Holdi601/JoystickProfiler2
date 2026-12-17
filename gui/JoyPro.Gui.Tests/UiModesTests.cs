using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Services.Help;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// Settings > Simpler views (MainWindowViewModel.UiModes.cs): Minimalist mode and the JoyPro 1 relation windows, kept for
// the next start, the pages they leave in the bar, no tours while they are on, and in the window: the explaining lines
// and the pictures hidden (Styles/UiModeStyles.axaml), the Binds page's New / Edit / Add action / Delete relation bar.
// The tests that keep settings use the test run's settings folder and run in the "TrayMode" collection that owns it.
[SupportedOSPlatform("windows")]
[Collection("TrayMode")]
public sealed class UiModesSettingsTests : IDisposable
{
    private readonly string uiSettings = Path.Combine(AppInfo.SettingsFolder, "ui-settings.json");

    public UiModesSettingsTests()
    {
        Directory.CreateDirectory(AppInfo.SettingsFolder);
        File.Delete(uiSettings);
    }

    public void Dispose() => File.Delete(uiSettings);

    private static MainWindowViewModel Vm(bool persist) =>
        new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: persist) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };

    private static string[] Bar(MainWindowViewModel vm) => vm.NavPages.Where(p => p.IsShownInBar).Select(p => p.Id).ToArray();

    [Fact]
    public void Modes_OffByDefault_KeptForTheNextStart_AndShapeTheBar()
    {
        MainWindowViewModel vm = Vm(persist: true);
        Assert.False(vm.MinimalistMode);
        Assert.False(vm.RelationWindowsMode);
        Assert.Contains("start", Bar(vm));
        Assert.Contains("relations", Bar(vm));
        Assert.Contains(vm.SettingsSections, s => s.Id == "views");

        vm.MinimalistMode = true;
        Assert.Equal(["relations", "binds", "export", "settings"], Bar(vm));
        Assert.False(vm.ShowExplanations);
        Assert.False(vm.ShowDeviceImagery);
        using (JsonDocument json = JsonDocument.Parse(File.ReadAllText(uiSettings)))
            Assert.True(json.RootElement.GetProperty("minimalistMode").GetBoolean());

        MainWindowViewModel second = Vm(persist: true);
        // The window leaves the Start page once it is there (posted at the start).
        second.EnsureStageAllowedByMode();
        Assert.Equal(UiStage.Relations, second.CurrentStage);
        Assert.True(second.MinimalistMode);
        Assert.False(second.RelationWindowsMode);
        Assert.Equal(["relations", "binds", "export", "settings"], Bar(second));
        Assert.Equal(UiStage.Relations, second.FirstAllowedStage());

        second.RelationWindowsMode = true;
        Assert.Equal(["binds", "export", "settings"], Bar(second));
        Assert.False(second.ShowAutoTools);
        Assert.Equal(UiStage.Binds, second.FirstAllowedStage());

        MainWindowViewModel third = Vm(persist: true);
        Assert.True(third.MinimalistMode);
        Assert.True(third.RelationWindowsMode);
        Assert.Equal("Minimalist, JoyPro 1 relation windows", third.UiModesSummary);
        third.MinimalistMode = false;
        Assert.Contains("start", Bar(third));
        Assert.Contains("modifiers", Bar(third));
        Assert.DoesNotContain("relations", Bar(third));
        third.RelationWindowsMode = false;

        MainWindowViewModel fourth = Vm(persist: true);
        Assert.False(fourth.MinimalistMode);
        Assert.False(fourth.RelationWindowsMode);
        Assert.Equal(Bar(Vm(persist: false)), Bar(fourth));
    }

    [Fact]
    public void Modes_LeaveThePagesTheUserHid_AndAHiddenPageStillOpensFromALink()
    {
        MainWindowViewModel vm = Vm(persist: false);
        vm.FindNavPage("export")!.IsVisible = false;
        vm.MinimalistMode = true;
        Assert.Equal(["relations", "binds", "settings"], Bar(vm));
        // The open page left the bar: the first page the mode keeps.
        Assert.Equal(UiStage.Relations, vm.CurrentStage);
        // A link to the Modifiers page: it shows while open, without the "hidden in the bar" hint of a page the user hid.
        vm.CurrentStage = UiStage.Modifiers;
        Assert.True(vm.FindNavPage("modifiers")!.IsShownInBar);
        Assert.False(vm.HasHiddenOpenPageHint);
        vm.MinimalistMode = false;
        Assert.False(vm.FindNavPage("export")!.IsVisible);
        Assert.Contains("hud", Bar(vm));
    }

    [Fact]
    public void Tours_AreOffInEitherMode()
    {
        MainWindowViewModel vm = Vm(persist: false);
        Assert.True(vm.ToursAvailable);
        vm.MinimalistMode = true;
        Assert.False(vm.ToursAvailable);
        vm.StartTour(TourCatalog.Quick, everyFeature: false);
        Assert.Null(vm.ActiveTour);
        Assert.Contains("Tours are off", vm.StatusText);
        vm.MinimalistMode = false;
        vm.RelationWindowsMode = true;
        vm.StartTour(TourCatalog.Quick, everyFeature: false);
        Assert.Null(vm.ActiveTour);
        // A tour that runs ends when a mode goes on.
        vm.RelationWindowsMode = false;
        vm.StartTour(TourCatalog.Quick, everyFeature: false);
        Assert.NotNull(vm.ActiveTour);
        vm.MinimalistMode = true;
        Assert.Null(vm.ActiveTour);
    }

    [Fact]
    public void JoyPro1Mode_HidesTheAutomaticTools_AndTheRelationsPageRedirects()
    {
        MainWindowViewModel vm = Vm(persist: false);
        Assert.True(vm.ShowAutoTools);
        vm.CurrentStage = UiStage.Binds;
        vm.IsAutoAssignPanelOpen = true;
        vm.RelationWindowsMode = true;
        Assert.False(vm.ShowAutoTools);
        Assert.False(vm.IsAutoAssignPanelOpen);
        Assert.False(vm.ShowAutoSetupCard);
        Assert.False(vm.ShowsSetupWizardButton);
        vm.CurrentStage = UiStage.Relations;
        Assert.Equal(UiStage.Binds, vm.CurrentStage);
        // "Add relation" anywhere: the Binds page and a new relation's window.
        vm.StartNewRelationCommand.Execute(null);
        Assert.Equal(UiStage.Binds, vm.CurrentStage);
        RelationWindowViewModel draft = Assert.Single(vm.RelationWindows);
        Assert.True(draft.IsDraft);
        Assert.Equal("New relation", draft.Title);
    }

    // In the window: the explaining lines with a fixed text and the pictures go, the view model's texts and the inputs stay;
    // the bar shows the four pages; the JoyPro 1 mode shows the relation bar and hides Auto Assign.
    [Fact]
    public void Window_Minimalist_HidesExplainingTextsAndPictures_KeepsStatusAndInputs()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm(persist: false);
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1280, 800));
            MainWindow window = (MainWindow)main.Window;
            vm.CurrentStage = UiStage.Settings;
            foreach (SettingsSectionItem section in vm.SettingsSections)
                section.IsExpanded = section.Id is "views" or "pages";
            main.Settle();
            Assert.NotEmpty(FixedCaptions(main.Page));
            Assert.NotEmpty(Pictures(main.Page));
            TextBlock summary = main.Page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == vm.NavPagesSummary);
            Assert.True(summary.IsEffectivelyVisible);

            vm.MinimalistMode = true;
            main.Settle();
            Assert.Empty(FixedCaptions(main.Page));
            Assert.Empty(Pictures(main.Page));
            // A text from the view model (the summary next to a section title) and a check box's text stay.
            summary = main.Page.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == vm.UiModesSummary);
            Assert.True(summary.IsEffectivelyVisible && summary.Bounds.Height > 0);
            CheckBox box = main.Page.GetVisualDescendants().OfType<CheckBox>().First(c => c.Name == "MinimalistModeBox");
            Assert.True(box.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Minimalist mode" && t.IsEffectivelyVisible && t.Bounds.Height > 0));
            Assert.Equal(["relations", "binds", "export", "settings"], window.NavBarOrder());

            vm.RelationWindowsMode = true;
            vm.CurrentStage = UiStage.Binds;
            main.Settle();
            Assert.Equal(["binds", "export", "settings"], window.NavBarOrder());
            Control bar = main.Page.GetVisualDescendants().OfType<Control>().First(c => c.Name == "SimpleRelationBar");
            Assert.True(bar.IsEffectivelyVisible);
            Assert.DoesNotContain(main.Page.GetVisualDescendants().OfType<ToggleButton>(),
                b => b.IsEffectivelyVisible && b.Command == vm.ToggleAutoAssignPanelCommand);
        });
    }

    private static List<TextBlock> FixedCaptions(Control page) =>
        page.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("caption") && t.Classes.Contains("fixedText") && !t.Classes.Contains("keep") && t.IsEffectivelyVisible && t.Bounds.Height > 0)
            .Where(t => !t.GetVisualAncestors().Any(a => a is Button or ToggleButton or CheckBox or RadioButton or MenuItem or ComboBoxItem ||
                                                          a is Border b && (b.Classes.Contains("warn") || b.Classes.Contains("error"))))
            .ToList();

    private static List<Image> Pictures(Control page) =>
        page.GetVisualDescendants().OfType<Image>().Where(i => i.IsEffectivelyVisible && i.Bounds.Width > 0 && i.Bounds.Height > 0).ToList();
}

// The shared context of the Relations and Binds pages and the JoyPro 1 relation windows, with the real engine on a
// profile in the test's own folder.
[SupportedOSPlatform("windows")]
[Collection("ProcessEnvironment")]
public sealed class UiModesRealEngineTests
{
    private const string Panel = "Test Panel #2 {03725130-D2C1-11F0-8003-444553540000}";

    private static void MakeProfile(string engine, UiFolder folder, string profile)
    {
        Engine(engine, folder, "--profile", profile, "relations", "add", "Parking brake", "--button", "--node", "MSFS2024:KEY_PARKING_BRAKES", "--group", "Brakes",
            "--device", Panel, "--input", "JOY_BTN1");
        Engine(engine, folder, "--profile", profile, "relations", "add", "Master warning", "--button", "--node", "MSFS2024:KEY_MASTER_WARNING_TOGGLE",
            "--device", Panel, "--input", "JOY_BTN2");
        Engine(engine, folder, "--profile", profile, "relations", "add", "Canopy", "--button", "--node", "MSFS2024:KEY_TOGGLE_AIRCRAFT_EXIT");
    }

    private static async Task Loaded(MainWindowViewModel vm)
    {
        await vm.RefreshRelationsCommand.ExecuteAsync(null);
        await vm.RefreshBindsCommand.ExecuteAsync(null);
    }

    private static async Task Idle(MainWindowViewModel vm)
    {
        Stopwatch watch = Stopwatch.StartNew();
        await Task.Delay(50);
        while (vm.IsBusy && watch.Elapsed < TimeSpan.FromSeconds(30))
            await Task.Delay(50);
    }

    [Fact]
    public async Task Context_GoesFromRelationsToBinds_AndBack_AlsoWithAPageBetween()
    {
        string? engine = FindEngine();
        if (engine == null)
            return;
        using UiFolder folder = new();
        string profile = folder.Profile();
        MakeProfile(engine, folder, profile);
        MainWindowViewModel vm = folder.Vm(engine, profile);
        await Loaded(vm);

        vm.CurrentStage = UiStage.Relations;
        vm.RelationSearchText = "brake";
        vm.RelationFilter.SelectGroups("Brakes");
        vm.RelationFilter.SetBoundCommand.Execute("bound");
        vm.SelectedRelation = vm.Relations.Single(r => r.Name == "Parking brake");

        vm.CurrentStage = UiStage.Binds;
        Assert.Equal("brake", vm.BindSearchText);
        Assert.Equal(["Brakes"], vm.BindFilter.ToState().Groups);
        Assert.Equal("bound", vm.BindFilter.Bound);
        Assert.Equal("Parking brake", vm.SelectedBind?.RelationName);
        await Idle(vm);
        // The Binds page read the profile again: the relation stays selected, the list filtered as on Relations.
        Assert.Equal("Parking brake", vm.SelectedBind?.RelationName);
        Assert.Equal(["Parking brake"], vm.Binds.Select(b => b.RelationName).ToArray());

        // Back, with the Start page in between: what was picked on Binds goes to Relations.
        vm.BindSearchText = string.Empty;
        vm.BindFilter.ClearAll();
        vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Master warning");
        vm.CurrentStage = UiStage.Start;
        vm.CurrentStage = UiStage.Relations;
        Assert.Equal(string.Empty, vm.RelationSearchText);
        Assert.Empty(vm.RelationFilter.ToState().Groups);
        Assert.Equal("all", vm.RelationFilter.Bound);
        Assert.Equal("Master warning", vm.SelectedRelation?.Name);
        await Idle(vm);
        Assert.Equal("Master warning", vm.SelectedRelation?.Name);
        Assert.Equal(3, vm.Relations.Count);
    }

    // Settings > My view with a profile open: moving the pages' parts around changes neither the choices nor the profile.
    [Fact]
    public void MyView_RandomParts_LeaveTheOpenProfileAlone()
    {
        string? engine = FindEngine();
        if (engine == null)
            return;
        using UiFolder folder = new();
        string profile = folder.Profile();
        MakeProfile(engine, folder, profile);
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = folder.Vm(engine, profile);
            AvaloniaRenderThread.Wait(Loaded(vm));
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 860));
            vm.CurrentStage = UiStage.Relations;
            AvaloniaRenderThread.Wait(Idle(vm));
            vm.SelectedRelation = vm.Relations.First(r => r.Name == "Parking brake");
            vm.CurrentStage = UiStage.Binds;
            AvaloniaRenderThread.Wait(Idle(vm));
            main.Settle();
            string before = File.ReadAllText(profile);
            MyViewTests.Shuffle(vm, main, 11, 80, _ => { }, () => AvaloniaRenderThread.Wait(Idle(vm)));
            AvaloniaRenderThread.Wait(Idle(vm));
            Assert.Equal("Parking brake", vm.SelectedRelation?.Name);
            Assert.Equal(before, File.ReadAllText(profile));
        });
    }

    [Fact]
    public async Task RelationWindows_OpenTwo_Edit_Undo_Delete_ProfileClose()
    {
        string? engine = FindEngine();
        if (engine == null)
            return;
        using UiFolder folder = new();
        string profile = folder.Profile();
        MakeProfile(engine, folder, profile);
        MainWindowViewModel vm = folder.Vm(engine, profile);
        List<ConfirmRequest> asked = [];
        bool answer = true;
        vm.ConfirmHandler = r =>
        {
            asked.Add(r);
            return Task.FromResult(answer);
        };
        await Loaded(vm);
        vm.RelationWindowsMode = true;
        List<RelationWindowViewModel> opened = [];
        vm.RelationWindowRequested += (_, w) => opened.Add(w);

        RelationWindowViewModel parking = vm.OpenRelationWindow("Parking brake")!;
        RelationWindowViewModel master = vm.OpenRelationWindow("Master warning")!;
        // The same relation again: its window comes to the front, no second one.
        int activated = 0;
        parking.ActivateRequested += (_, _) => activated++;
        Assert.Same(parking, vm.OpenRelationWindow("parking brake"));
        Assert.Equal(1, activated);
        Assert.Equal(2, vm.RelationWindows.Count);
        Assert.Equal(2, opened.Count);
        await parking.ReloadAsync();
        await master.ReloadAsync();
        Assert.Single(parking.Actions);
        Assert.Equal("MSFS2024", parking.Actions[0].Game);
        Assert.Equal("Brakes", parking.GroupsText);
        Assert.True(parking.HasBind);

        // Edit: groups (in the profile's history), then Undo from the window.
        parking.GroupsText = "Brakes, Ground";
        await parking.SaveGroupsCommand.ExecuteAsync(null);
        await parking.ReloadAsync();
        Assert.Contains("Ground", parking.GroupsText);
        Assert.Contains("Ground", vm.Relations.Single(r => r.Name == "Parking brake").Groups);
        await parking.UndoCommand.ExecuteAsync(null);
        await Idle(vm);
        await Loaded(vm);
        await parking.ReloadAsync();
        Assert.DoesNotContain("Ground", parking.GroupsText);

        // Rename: the window follows the new name.
        master.NameText = "Master caution";
        await master.RenameCommand.ExecuteAsync(null);
        Assert.Equal("Master caution", master.RelationName);
        Assert.False(master.IsClosed);
        Assert.Same(master, vm.FindRelationWindow("Master caution"));

        // Remove an action (asked), then delete the relation: always asked, "No" keeps it.
        await parking.RemoveActionCommand.ExecuteAsync(parking.Actions[0]);
        await parking.ReloadAsync();
        Assert.Empty(parking.Actions);
        answer = false;
        await master.DeleteCommand.ExecuteAsync(null);
        Assert.Equal("Delete the relation \"Master caution\"?", asked[^1].Title);
        Assert.Contains("Undo (Ctrl+Z)", asked[^1].Message);
        Assert.True(asked[^1].IsDanger);
        Assert.True(asked[^1].IsDelete);
        Assert.Contains(vm.Relations, r => r.Name == "Master caution");
        Assert.False(master.IsClosed);
        answer = true;
        await master.DeleteCommand.ExecuteAsync(null);
        Assert.DoesNotContain(vm.Relations, r => r.Name == "Master caution");
        Assert.True(master.IsClosed);
        Assert.Single(vm.RelationWindows);

        // New relation on the Binds page: a window with a name and the kind; the first action makes the relation.
        vm.NewSimpleRelationCommand.Execute(null);
        RelationWindowViewModel draft = vm.RelationWindows.Single(w => w.IsDraft);
        Assert.Empty(asked.Where(a => a.Title.StartsWith("Delete", StringComparison.Ordinal) && a.Title.Contains("New relation", StringComparison.Ordinal)));
        draft.NameText = "Gear";
        draft.GroupsText = "Ground";
        // A refresh of the list does not close it (it is not in the profile yet).
        await vm.RefreshRelationsCommand.ExecuteAsync(null);
        Assert.False(draft.IsClosed);
        await draft.AddActionCommand.ExecuteAsync(new BuilderSearchResultItem("MSFS2024", "KEY_PARKING_BRAKES", "Parking brakes", string.Empty, false, ["MSFS2024"], [], string.Empty));
        Assert.False(draft.IsDraft);
        Assert.Equal("Gear", draft.RelationName);
        Assert.Contains(vm.Relations, r => r.Name == "Gear" && r.Groups.Contains("Ground"));
        Assert.Same(draft, vm.FindRelationWindow("Gear"));
        Assert.Single(draft.Actions);
        // Delete from the Binds page's bar (the selected row's relation).
        vm.SelectedBind = vm.Binds.Single(b => b.RelationName == "Gear");
        await vm.DeleteBindRelationCommand.ExecuteAsync(null);
        Assert.Equal("Delete the relation \"Gear\"?", asked[^1].Title);
        Assert.Null(vm.FindRelationWindow("Gear"));

        // The profile closes: every window closes.
        vm.ProfilePath = string.Empty;
        Assert.True(parking.IsClosed);
        Assert.Empty(vm.RelationWindows);
    }

    // The window's action search filters (as in JoyPro 1): game, category, only unused; a game alone lists its whole
    // list; the filters are kept for the next window. A double-click on a Binds row opens the window, only in this mode.
    [Fact]
    public async Task RelationWindow_Filters_AndDoubleClickOnABindRow()
    {
        string? engine = FindEngine();
        if (engine == null)
            return;
        using UiFolder folder = new();
        string profile = folder.Profile();
        MakeProfile(engine, folder, profile);
        MainWindowViewModel vm = folder.Vm(engine, profile);
        await Loaded(vm);

        BindListItem row = vm.Binds.First(b => b.RelationName == "Parking brake");
        Assert.False(vm.OpenBindRowOnDoubleClick(row));
        Assert.Empty(vm.RelationWindows);
        vm.RelationWindowsMode = true;
        Assert.True(vm.OpenBindRowOnDoubleClick(row));
        RelationWindowViewModel window = Assert.Single(vm.RelationWindows);
        Assert.Equal("Parking brake", window.RelationName);
        Assert.False(vm.OpenBindRowOnDoubleClick(null));

        await window.ReloadAsync();
        await window.LoadFiltersAsync();
        Assert.Equal("All games", window.GameFilters[0].Label);
        Assert.Contains(window.GameFilters, g => g.Key == "MSFS2024");
        Assert.Same(window.GameFilters[0], window.SelectedGameFilter);
        Assert.False(window.HasActiveFilter);

        // A game, nothing typed: its whole list, and its categories to choose from.
        window.SelectedGameFilter = window.GameFilters.First(g => g.Key == "MSFS2024");
        await WaitFor(() => window.SearchResults.Count > 0 && window.ShowCategoryFilter);
        Assert.All(window.SearchResults, r => Assert.Equal("MSFS2024", r.Game));
        Assert.True(window.HasActiveFilter);
        int all = window.SearchResults.Count;

        // Typed words within the game; Only unused hides what a relation has already.
        window.SearchText = "parking brake";
        await window.SearchCommand.ExecuteAsync(null);
        Assert.Contains(window.SearchResults, r => r.Id == "KEY_PARKING_BRAKES");
        Assert.All(window.SearchResults, r => Assert.Equal("MSFS2024", r.Game));
        window.OnlyUnused = true;
        await WaitFor(() => !window.SearchResults.Any(r => r.Id == "KEY_PARKING_BRAKES"));
        Assert.True(vm.RelationWindowFilter.OnlyUnused);

        // A category: only its rows.
        window.SearchText = string.Empty;
        window.OnlyUnused = false;
        RelationWindowFilterOption category = window.CategoryFilters.Skip(1).First();
        window.SelectedCategoryFilter = category;
        await WaitFor(() => window.SearchResults.Count > 0 && window.SearchResults.Count < all);
        Assert.Equal(category.Key, vm.RelationWindowFilter.Category);

        // The next window starts with the same filters; Reset filters goes back to all games.
        RelationWindowViewModel other = vm.OpenRelationWindow("Master warning")!;
        await other.ReloadAsync();
        await other.LoadFiltersAsync();
        await WaitFor(() => other.SelectedCategoryFilter?.Key == category.Key);
        Assert.Equal("MSFS2024", other.SelectedGameFilter?.Key);
        await other.ClearFiltersCommand.ExecuteAsync(null);
        Assert.Equal(string.Empty, other.SelectedGameFilter?.Key);
        Assert.False(other.HasActiveFilter);
        Assert.Empty(other.SearchResults);
        Assert.Equal(RelationWindowFilterState.None, vm.RelationWindowFilter);
    }

    // Tester wish (2.7.12): in a relation's window, choose which aircraft an action goes to, as ticks with All/None, and
    // the same ticks for the aircraft of an action the relation has.
    [Fact]
    public async Task RelationWindow_AircraftTicks_WhenAddingAndEditing()
    {
        string? engine = FindEngine();
        if (engine == null)
            return;
        using UiFolder folder = new();
        string profile = folder.Profile();
        MakeProfile(engine, folder, profile);
        MainWindowViewModel vm = folder.Vm(engine, profile);
        await Loaded(vm);
        vm.RelationWindowsMode = true;
        RelationWindowViewModel window = vm.OpenRelationWindow("Parking brake")!;
        await window.ReloadAsync();
        await window.LoadFiltersAsync();

        window.SelectedGameFilter = window.GameFilters.First(g => g.Key == "DCS");
        await Task.Delay(300);
        window.SearchText = "wheel brake";
        await window.SearchCommand.ExecuteAsync(null);
        await WaitFor(() => window.SearchResults.Any(r => r.Game == "DCS" && r.HasAircraft && r.Aircraft!.Items.Count >= 2));
        BuilderSearchResultItem row = window.SearchResults.First(r => r.Game == "DCS" && r.HasAircraft && r.Aircraft!.Items.Count >= 2);
        row.Aircraft!.SelectNoneCommand.Execute(null);
        string only = row.Aircraft.Items[0].Plane;
        row.Aircraft.Items[0].IsChecked = true;
        Assert.Equal([only], row.SelectedPlanes);
        await window.AddActionCommand.ExecuteAsync(row);
        await WaitFor(() => window.Actions.Any(a => a.Id == row.Id));
        RelationWindowAction added = window.Actions.First(a => a.Id == row.Id && a.IsDcs);
        Assert.Equal([only], added.Planes);

        // Aircraft...: every aircraft of the id, the action's one ticked.
        await window.EditAircraftCommand.ExecuteAsync(added);
        Assert.True(added.IsEditingPlanes);
        Assert.True(added.HasAircraftChecks);
        Assert.Equal([only], added.Aircraft!.CheckedPlanes);
        Assert.True(added.Aircraft.Items.Count >= 2);
    }

    private static async Task WaitFor(Func<bool> done)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!done() && watch.Elapsed < TimeSpan.FromSeconds(30))
            await Task.Delay(50);
        Assert.True(done(), "timed out");
    }

    // Renders for a look by hand (JOYPRO_UIMODES_OUT): the main window in Minimalist mode, the Binds page in the JoyPro 1
    // mode, and a relation window.
    [Fact]
    public void Render_MinimalistBindsJp1AndARelationWindow()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_UIMODES_OUT");
        string? engine = FindEngine();
        if (string.IsNullOrWhiteSpace(outDir) || engine == null)
            return;
        Directory.CreateDirectory(outDir);
        using UiFolder folder = new();
        string profile = folder.Profile();
        MakeProfile(engine, folder, profile);
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = folder.Vm(engine, profile);
            AvaloniaRenderThread.Wait(Loaded(vm));
            vm.MinimalistMode = true;
            using (HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 860)))
            {
                vm.CurrentStage = UiStage.Relations;
                AvaloniaRenderThread.Wait(Idle(vm));
                vm.SelectedRelation = vm.Relations.First(r => r.Name == "Parking brake");
                AvaloniaRenderThread.Wait(Idle(vm));
                main.Settle();
                Save(main.Render(), Path.Combine(outDir, "minimalist-relations.png"));
                vm.CurrentStage = UiStage.Binds;
                AvaloniaRenderThread.Wait(Idle(vm));
                main.Settle();
                Save(main.Render(), Path.Combine(outDir, "minimalist-binds.png"));
                vm.CurrentStage = UiStage.Settings;
                foreach (SettingsSectionItem section in vm.SettingsSections)
                    section.IsExpanded = section.Id == "views";
                vm.MoveSettingsSection(vm.FindSettingsSection("views")!, 0);
                main.Settle();
                Save(main.Render(), Path.Combine(outDir, "minimalist-settings.png"));

                vm.MinimalistMode = false;
                vm.RelationWindowsMode = true;
                vm.CurrentStage = UiStage.Binds;
                AvaloniaRenderThread.Wait(Idle(vm));
                vm.SelectedBind = vm.Binds.First(b => b.RelationName == "Parking brake");
                AvaloniaRenderThread.Wait(Idle(vm));
                main.Settle();
                Save(main.Render(), Path.Combine(outDir, "jp1-binds.png"));
            }
            RelationWindowViewModel relation = vm.OpenRelationWindow("Parking brake")!;
            AvaloniaRenderThread.Wait(relation.ReloadAsync());
            relation.SearchText = "parking";
            relation.Actions[0].IsEditingPlanes = false;
            // The filters: one game, the search within it.
            AvaloniaRenderThread.Wait(relation.LoadFiltersAsync());
            relation.SelectedGameFilter = relation.GameFilters.First(g => g.Key == "MSFS2024");
            AvaloniaRenderThread.Wait(WaitFor(() => relation.ShowCategoryFilter && !relation.IsSearching && relation.SearchResults.Count > 0 &&
                                                    relation.SearchResults.All(r => r.Game == "MSFS2024")));
            using HiddenWindow window = HiddenWindow.Create(new RelationWindow { DataContext = relation }, new Size(980, 640));
            window.Settle();
            Save(window.Render(), Path.Combine(outDir, "relation-window.png"));
            vm.MinimalistMode = true;
            window.Settle();
            Save(window.Render(), Path.Combine(outDir, "relation-window-minimalist.png"));
            vm.MinimalistMode = false;
            vm.NewSimpleRelationCommand.Execute(null);
            RelationWindowViewModel newOne = vm.RelationWindows.Single(w => w.IsDraft);
            AvaloniaRenderThread.Wait(newOne.LoadFiltersAsync());
            AvaloniaRenderThread.Wait(WaitFor(() => !newOne.IsSearching && newOne.SearchResults.Count > 0));
            using HiddenWindow draft = HiddenWindow.Create(new RelationWindow { DataContext = newOne }, new Size(980, 640));
            draft.Settle();
            Save(draft.Render(), Path.Combine(outDir, "relation-window-new.png"));
        });
    }

    private static void Save(RenderTargetBitmap bitmap, string file)
    {
        using (bitmap)
            bitmap.Save(file);
    }

    private static string? FindEngine()
    {
        if (Environment.GetEnvironmentVariable("JOYPRO_TEST_ENGINE") is { Length: > 0 } other)
            return File.Exists(other) ? other : null;
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        string? path = dir == null ? null : Path.Combine(dir.FullName, "engine", "bin", "x64", TestEngine.Configuration, "engine.exe");
        return path != null && File.Exists(path) ? path : null;
    }

    private static void Engine(string engine, UiFolder folder, params string[] args)
    {
        ProcessStartInfo info = new(engine) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string arg in args)
            info.ArgumentList.Add(arg);
        info.Environment["JOYPRO_DATA_DIR"] = folder.Data;
        info.Environment["JOYPRO_ENGINE_SERVER"] = "off";
        info.Environment["JOYPRO_TEST_IGNORE_RUNNING_GAMES"] = "1";
        using Process process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, "engine " + string.Join(" ", args) + " failed: " + output + error);
    }

    private sealed class UiFolder : IDisposable
    {
        private readonly Dictionary<string, string?> previous = new();

        public UiFolder()
        {
            Root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "uimodes-" + Guid.NewGuid().ToString("N"));
            Data = Path.Combine(Root, "data");
            Directory.CreateDirectory(Data);
            foreach ((string name, string value) in new[] { ("JOYPRO_DATA_DIR", Data), ("JOYPRO_ENGINE_SERVER", "off"), ("JOYPRO_TEST_IGNORE_RUNNING_GAMES", "1") })
            {
                previous[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        public string Root { get; }

        public string Data { get; }

        public string Profile() => Path.Combine(Root, "test.pr0file");

        public MainWindowViewModel Vm(string engine, string profile) =>
            new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };

        public void Dispose()
        {
            foreach ((string name, string? value) in previous)
                Environment.SetEnvironmentVariable(name, value);
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception)
            {
                // A file still open: the temp folder is cleaned later.
            }
        }
    }
}
