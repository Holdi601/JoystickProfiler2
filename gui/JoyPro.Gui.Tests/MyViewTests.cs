using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using JoyPro.Gui.Views.Controls;
using Xunit;
using Xunit.Abstractions;

namespace JoyPro.Gui.Tests;

// Settings > My view (MainWindowViewModel.MyView.cs, ViewParts, ViewArranger, ViewEditLayer): parts of the window hidden,
// moved and resized by the user, kept for the next start, shared as a file, and JoyPro's own window back exactly as it was.
[SupportedOSPlatform("windows")]
[Collection("TrayMode")]
public sealed class MyViewTests : IDisposable
{
    private readonly string uiSettings = Path.Combine(AppInfo.SettingsFolder, "ui-settings.json");
    private readonly string folder = Directory.CreateTempSubdirectory("joypro-view").FullName;
    private readonly ITestOutputHelper output;

    public MyViewTests(ITestOutputHelper output)
    {
        this.output = output;
        Directory.CreateDirectory(AppInfo.SettingsFolder);
        File.Delete(uiSettings);
    }

    public void Dispose()
    {
        File.Delete(uiSettings);
        Directory.Delete(folder, recursive: true);
    }

    private static MainWindowViewModel Vm(bool persist = false) =>
        new(new NoviceGuiTests.NoviceFakeEngine(), new AxisTuningFakeCapture(), loadPersistedUiSettings: persist) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };

    private static ViewPart Button(string text, string path = "0/1") => new() { Area = "binds", Type = "Button", Text = text, Path = path };

    // ---- the list of changes and the file ----

    [Fact]
    public void Changes_AreKeptForTheNextStart_AndUndoAndRedoWork()
    {
        MainWindowViewModel vm = Vm(persist: true);
        Assert.Contains(vm.SettingsSections, s => s.Id == MainWindowViewModel.MyViewSectionId);
        Assert.False(vm.HasViewChanges);
        vm.ToggleHiddenPart(Button("Auto Assign"));
        vm.MovePart(Button("Undo", "0/2"), Button("Redo", "0/3"), ViewSide.Right);
        vm.ResizePart(Button("Undo", "0/2"), 240, null);
        Assert.Equal("Hidden: 1, moved: 1, resized: 1", vm.MyViewSummary);

        MainWindowViewModel second = Vm(persist: true);
        Assert.Equal(3, second.ViewChanges.Count);
        Assert.True(second.IsPartHidden(Button("Auto Assign")));
        ViewChange move = second.ViewChanges.Single(c => c.Kind == ViewChangeKind.Move);
        Assert.Equal(ViewSide.Right, move.Side);
        Assert.Equal("Redo", move.Target!.Text);
        Assert.Equal(240, second.ViewChanges.Single(c => c.Kind == ViewChangeKind.Size).Width);

        vm.UndoViewChangeCommand.Execute(null);
        Assert.Equal(2, vm.ViewChanges.Count);
        vm.RedoViewChangeCommand.Execute(null);
        Assert.Equal(3, vm.ViewChanges.Count);
        // Put back: everything about one part.
        vm.PutPartBack(Button("Undo", "0/2"));
        Assert.Equal("Auto Assign", Assert.Single(vm.ViewChanges).Part.Text);
        // Hidden again = shown.
        vm.ToggleHiddenPart(Button("Auto Assign"));
        Assert.False(vm.HasViewChanges);
        Assert.Empty(Vm(persist: true).ViewChanges);
    }

    [Fact]
    public void AView_GoesThroughAFile_AndTheEarlierViewComesBack_AlsoAfterARestart()
    {
        MainWindowViewModel maker = Vm();
        maker.MinimalistMode = true;
        maker.FindNavPage("export")!.IsVisible = false;
        maker.ToggleHiddenPart(Button("Auto Assign"));
        maker.MovePart(Button("Undo", "0/2"), Button("Redo", "0/3"), ViewSide.Top, height: 300);
        maker.MoveSettingsSection(maker.FindSettingsSection("language")!, 0);
        string file = Path.Combine(folder, "calm.joypro-view");
        Assert.True(maker.ExportMyView(file));
        string json = File.ReadAllText(file);
        // Nothing about the maker: no folder, no profile, no user name.
        Assert.DoesNotContain(Environment.UserName, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\\\\", json);

        MainWindowViewModel user = Vm(persist: true);
        user.ToggleHiddenPart(Button("Mine"));
        Assert.True(user.ImportMyView(file));
        Assert.True(user.MinimalistMode);
        Assert.False(user.FindNavPage("export")!.IsVisible);
        Assert.Equal("language", user.SettingsSections[0].Id);
        Assert.Equal(2, user.ViewChanges.Count);
        Assert.Equal(300, user.ViewChanges[1].Height);
        Assert.True(user.HasPreviousView);

        MainWindowViewModel later = Vm(persist: true);
        Assert.True(later.HasPreviousView);
        Assert.True(later.MinimalistMode);
        later.RestorePreviousViewCommand.Execute(null);
        Assert.False(later.MinimalistMode);
        Assert.True(later.FindNavPage("export")!.IsVisible);
        Assert.Equal("Mine", Assert.Single(later.ViewChanges).Part.Text);
        // Pressed again it changes back.
        later.RestorePreviousViewCommand.Execute(null);
        Assert.True(later.MinimalistMode);
        Assert.Equal(2, later.ViewChanges.Count);
        // A reset asks and can be taken back the same way.
        later.ResetMyViewCommand.Execute(null);
        Assert.False(later.HasViewChanges);
        later.RestorePreviousViewCommand.Execute(null);
        Assert.Equal(2, later.ViewChanges.Count);
    }

    // Several shared views tried one after the other, with a restart between: the user's own one is still there.
    [Fact]
    public void SeveralImports_KeepTheOwnView()
    {
        MainWindowViewModel maker = Vm(persist: false);
        string[] files = ["one", "two", "three"];
        foreach (string name in files)
        {
            maker.ToggleHiddenPart(Button(name));
            Assert.True(maker.ExportMyView(Path.Combine(folder, name + ".joypro-view")));
        }
        MainWindowViewModel user = Vm(persist: true);
        user.ToggleHiddenPart(Button("Mine"));
        Assert.True(user.ImportMyView(Path.Combine(folder, "one.joypro-view")));
        user = Vm(persist: true);
        Assert.True(user.ImportMyView(Path.Combine(folder, "two.joypro-view")));
        user.RestorePreviousViewCommand.Execute(null);
        Assert.Equal("Mine", Assert.Single(user.ViewChanges).Part.Text);
        user.RestorePreviousViewCommand.Execute(null);
        Assert.True(user.ImportMyView(Path.Combine(folder, "three.joypro-view")));
        user.RestorePreviousViewCommand.Execute(null);
        Assert.Equal("Mine", Assert.Single(user.ViewChanges).Part.Text);
        // An imported view with a change of the user's is the user's own.
        user.RestorePreviousViewCommand.Execute(null);
        user.ToggleHiddenPart(Button("Extra"));
        Assert.True(user.ImportMyView(Path.Combine(folder, "one.joypro-view")));
        user.RestorePreviousViewCommand.Execute(null);
        Assert.Contains(user.ViewChanges, c => c.Part.Text == "Extra");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"changes\":[]}")]
    [InlineData("{\"format\":\"something else\"}")]
    [InlineData("{\"format\":\"joypro-view\",\"version\":99}")]
    [InlineData("{\"format\":\"joypro-view\",\"changes\":[{\"kind\":\"explode\"}]}")]
    public void ABadFile_ChangesNothing(string text)
    {
        string file = Path.Combine(folder, "bad.joypro-view");
        File.WriteAllText(file, text);
        MainWindowViewModel vm = Vm();
        vm.ToggleHiddenPart(Button("Mine"));
        Assert.False(vm.ImportMyView(file));
        Assert.Equal("Mine", Assert.Single(vm.ViewChanges).Part.Text);
        Assert.False(vm.HasPreviousView);
        Assert.Contains("could not be imported", vm.StatusText);
    }

    [Fact]
    public void AFileWithOddChanges_KeepsOnlyWhatMakesSense()
    {
        ViewTemplate view = ViewTemplate.Parse("""
            { "format": "joypro-view", "version": 1, "pageOrder": null, "hiddenPages": ["settings", "nonsense", "", null],
              "changes": [ null, {}, { "kind": "hide", "part": null }, { "kind": "hide", "part": { "area": "binds", "type": "Button", "text": "A", "inside": null } },
                { "kind": "hide", "part": { "area": "binds", "type": "Button", "text": "A" } },
                { "kind": "move", "part": { "area": "binds", "type": "Button", "text": "B" } },
                { "kind": "size", "part": { "area": "binds", "type": "Button", "text": "B" } },
                { "kind": "size", "part": { "area": "binds", "type": "Button", "text": "C" }, "width": -5, "height": 999999 } ] }
            """);
        Assert.Equal(2, view.Changes.Count);
        Assert.Null(view.Changes[1].Width);
        Assert.Equal(4000, view.Changes[1].Height);
        // The Settings page cannot be hidden by a file either.
        string file = Path.Combine(folder, "odd.joypro-view");
        File.WriteAllText(file, view.ToJson());
        MainWindowViewModel vm = Vm();
        Assert.True(vm.ImportMyView(file));
        Assert.True(vm.FindNavPage("settings")!.IsVisible);
        Assert.Equal(Vm().NavPages.Select(p => p.Id), vm.NavPages.Select(p => p.Id));
    }

    // ---- in the window ----

    private static readonly UiStage[] Stages = Enum.GetValues<UiStage>().Distinct().ToArray();

    private static List<Control> PartsOfAllPages(Control content) =>
        content.GetLogicalDescendants().OfType<Control>().Where(c => ViewParts.GetArea(c) is { Length: > 0 }).SelectMany(Parts).ToList();

    private static List<Control> Parts(Control area) =>
        area.GetLogicalDescendants().OfType<Control>().Where(c => ViewParts.IsPart(c) && ViewParts.Describe(c) is { IsInRows: false }).ToList();

    // Every control with its children, in their order, and the values a view may touch.
    private static string Picture(Control root)
    {
        StringBuilder sb = new();
        Write(root, 0);
        return sb.ToString();

        void Write(Control control, int depth)
        {
            sb.Append(' ', depth).Append(control.GetType().Name).Append('#').Append(control.Name).Append(' ').Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(control));
            foreach (AvaloniaProperty p in new AvaloniaProperty[] { Visual.IsVisibleProperty, Visual.OpacityProperty, Layoutable_Width, Layoutable_Height, Layoutable_MinWidth, Layoutable_MaxWidth, DockPanel.DockProperty,
                Avalonia.Layout.Layoutable.HorizontalAlignmentProperty, Avalonia.Layout.Layoutable.VerticalAlignmentProperty })
                sb.Append('|').Append(control.GetValue(p));
            sb.Append('|').Append(control.IsSet(StyledElement.DataContextProperty)).Append(control.DataContext?.GetType().Name).Append('\n');
            // (The button for the earlier view shows after the reset: there is one then.)
            // Rows of lists are made anew by Avalonia whenever a list comes back into the window.
            foreach (Control child in control.GetLogicalChildren().OfType<Control>().Where(c => c.TemplatedParent == null && c.Name != "EarlierViewButton" && ViewParts.Step(control, c) != "*"))
                Write(child, depth + 1);
        }
    }

    private static readonly AvaloniaProperty Layoutable_Width = Avalonia.Layout.Layoutable.WidthProperty;
    private static readonly AvaloniaProperty Layoutable_Height = Avalonia.Layout.Layoutable.HeightProperty;
    private static readonly AvaloniaProperty Layoutable_MinWidth = Avalonia.Layout.Layoutable.MinWidthProperty;
    private static readonly AvaloniaProperty Layoutable_MaxWidth = Avalonia.Layout.Layoutable.MaxWidthProperty;

    private static Control Content(HiddenWindow main) => ((MainWindow)main.Window).ViewEditLayer.ContentForTests!;

    // Every part of every page is found again by its name alone: the one part, not a look-alike.
    [Fact]
    public void EveryPart_IsFoundAgain()
    {
        AvaloniaRenderThread.Run(() =>
        {
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = Vm() }, new Size(1400, 900));
            main.Settle();
            Control content = Content(main);
            List<Control> parts = PartsOfAllPages(content);
            output.WriteLine("parts: " + parts.Count);
            Assert.True(parts.Count > 1000, parts.Count.ToString());
            Assert.Equal(17, parts.Select(p => ViewParts.Describe(p)!.Area).Distinct().Count());
            Dictionary<string, List<Control>> candidates = ViewParts.Candidates(content, parts.Select(p => p.GetType().Name).ToHashSet());
            List<string> wrong = [];
            foreach (Control part in parts)
            {
                // As it comes back from the file.
                ViewPart name = JsonSerializer.Deserialize<ViewPart>(JsonSerializer.Serialize(ViewParts.Describe(part)))!;
                if (!ReferenceEquals(ViewParts.Find(name, candidates), part))
                    wrong.Add(name.Key.Replace('\u001f', ' '));
            }
            Assert.True(wrong.Count == 0, wrong.Count + " not found: " + string.Join("\n", wrong.Take(20)));
        });
    }

    [Fact]
    public void Hide_Move_Resize_InTheWindow_AndBack()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm();
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            MainWindow window = (MainWindow)main.Window;
            vm.CurrentStage = UiStage.Settings;
            foreach (SettingsSectionItem section in vm.SettingsSections)
                section.IsExpanded = section.Id is "views" or "pages" or MainWindowViewModel.MyViewSectionId or "looking";
            main.Settle();
            Control content = Content(main);
            string before = Picture(content);
            Control Named(string name) => content.GetLogicalDescendants().OfType<Control>().First(c => c.Name == name);
            Control minimalist = Named("MinimalistModeBox"), check = Named("CheckInOwnWindowBox"), profile = (Control)Named("ProfileHeaderGrid").Parent!, export = Named("SettingsHeadTrackingYesRadio");

            vm.StartViewEditingCommand.Execute(null);
            Assert.True(window.ViewEditLayer.IsVisible);
            // While editing a hidden part is pale but there.
            window.ViewEditLayer.Choose(check);
            window.ViewEditLayer.HideChosen();
            main.Settle();
            Assert.True(check.IsVisible);
            Assert.True(check.Opacity < 0.5);
            vm.EndViewEditingCommand.Execute(null);
            main.Settle();
            Assert.False(check.IsVisible);
            Assert.Equal(1, check.Opacity);

            // A check box below an answer of another section, and that answer into the top bar: they still work there.
            window.ViewEditLayer.Drop(minimalist, export, ViewSide.Bottom);
            window.ViewEditLayer.Drop(export, profile, ViewSide.Right);
            window.ViewEditLayer.ResizeTo(minimalist, new Size(420, minimalist.Bounds.Height), minimalist.Bounds.Size);
            main.Settle();
            Assert.Equal(4, vm.ViewChanges.Count);
            Assert.All(vm.ViewChangeItems, i => Assert.False(i.IsMissing));
            Assert.Same(vm, minimalist.DataContext);
            Assert.Equal(420, minimalist.Bounds.Width);
            Assert.True(export.IsEffectivelyVisible);
            Assert.Equal("header", ViewParts.Describe(export)!.Area);
            Assert.Contains("now on Top bar", vm.ViewChangeItems.Single(i => i.Change.Part.Name == "SettingsHeadTrackingYesRadio").Where);
            ((CheckBox)minimalist).IsChecked = true;
            Assert.True(vm.MinimalistMode);
            vm.MinimalistMode = false;
            Assert.False(((CheckBox)minimalist).IsChecked);

            vm.ResetMyViewCommand.Execute(null);
            main.Settle();
            Assert.Equal(before, Picture(content));
            // The next window has the view from its first moment.
            vm.RestorePreviousViewCommand.Execute(null);
            using HiddenWindow second = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            second.Settle();
            Assert.False(Content(second).GetLogicalDescendants().OfType<Control>().First(c => c.Name == "CheckInOwnWindowBox").IsVisible);
        });
    }

    [Fact]
    public void WhatBringsEverythingBack_CannotBeHidden()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm();
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            vm.CurrentStage = UiStage.Settings;
            main.Settle();
            Control content = Content(main);
            List<Control> all = content.GetLogicalDescendants().OfType<Control>().ToList();
            foreach (SettingsSection section in all.OfType<SettingsSection>())
                Assert.Equal(section.SectionId is not (MainWindowViewModel.MyViewSectionId or "views" or "pages"), ViewParts.CanHide(section));
            Control button = all.First(c => c.Name == "ChangeMyViewButton");
            Assert.False(ViewParts.IsPart(button));
            // Nor anything around them, nor the page buttons.
            Assert.All(button.GetLogicalAncestors().OfType<SettingsSection>().Single().GetLogicalAncestors().OfType<Control>().Where(ViewParts.IsPart), c => Assert.False(ViewParts.CanHide(c)));
            Assert.False(ViewParts.IsPart(all.First(c => c.Name == "Nav_settings")));
            Assert.False(ViewParts.IsPart(all.First(c => c.Name == "NavBar")));
            Assert.False(ViewParts.CanHide(all.First(c => c.Name == "CompactBusyRow")));
            // A hand-made file cannot do it either.
            ViewPart part = ViewParts.Describe(all.OfType<SettingsSection>().First(s => s.SectionId == "pages"))!;
            vm.ToggleHiddenPart(part);
            main.Settle();
            Assert.True(all.OfType<SettingsSection>().First(s => s.SectionId == "pages").IsVisible);
            Assert.True(Assert.Single(vm.ViewChangeItems).IsMissing);
        });
    }

    // Rows of a list: hidden in every row, also in rows that appear later.
    [Fact]
    public void APartOfAListRow_IsHiddenInEveryRow()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm();
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            MainWindow window = (MainWindow)main.Window;
            vm.CurrentStage = UiStage.Settings;
            foreach (SettingsSectionItem section in vm.SettingsSections)
                section.IsExpanded = section.Id == "pages";
            main.Settle();
            List<Button> Arrows() => Content(main).GetVisualDescendants().OfType<Button>().Where(b => b.Command == vm.MoveNavPageUpCommand).ToList();
            Assert.True(Arrows().Count > 5);
            window.ViewEditLayer.Choose(Arrows()[2]);
            Assert.False(ViewParts.CanMove(Arrows()[2]));
            window.ViewEditLayer.HideChosen();
            main.Settle();
            Assert.All(Arrows(), b => Assert.False(b.IsVisible));
            Assert.All(Content(main).GetVisualDescendants().OfType<Button>().Where(b => b.Command == vm.MoveNavPageDownCommand), b => Assert.True(b.IsVisible));
            vm.UndoViewChangeCommand.Execute(null);
            Assert.All(Arrows(), b => Assert.True(b.IsVisible));
        });
    }

    // Many random changes over all pages: JoyPro's own window comes back exactly, no setting of the view model changes by
    // moving its controls, and the same view gives the same window again.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomViews_GoOnAndComeOffCleanly(int seed)
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm();
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            Shuffle(vm, main, seed, 120, output.WriteLine);
        });
    }

    // What a user does: 60 buttons, boxes and texts. Quick enough not to be noticed, also at the start of JoyPro.
    [Fact]
    public void AUsualView_IsOnAtOnce()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm();
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            MainWindow window = (MainWindow)main.Window;
            vm.CurrentStage = UiStage.Binds;
            main.Settle();
            List<Control> small = PartsOfAllPages(Content(main)).Where(c => c is Avalonia.Controls.Button or CheckBox or TextBox or TextBlock && ViewParts.CanMove(c) && ViewParts.CanHide(c)).ToList();
            vm.StartViewEditingCommand.Execute(null);
            Random random = new(7);
            for (int i = 0; i < 60; i++)
            {
                ViewPart part = window.Arranger.NameOf(small[random.Next(small.Count)])!;
                if (i % 2 == 0)
                    vm.ToggleHiddenPart(part);
                else
                    vm.MovePart(part, window.Arranger.NameOf(small[random.Next(small.Count)])!, (ViewSide)random.Next(4));
            }
            Stopwatch clock = Stopwatch.StartNew();
            vm.EndViewEditingCommand.Execute(null);
            long end = clock.ElapsedMilliseconds;
            MainWindow next = new() { DataContext = vm };
            clock.Restart();
            next.Arranger.Apply(vm.ViewChanges, editMode: false);
            output.WriteLine($"parts of a usual view: put on in {end} ms, at the start in {clock.ElapsedMilliseconds} ms, not possible: {next.Arranger.Missing.Count}");
            Assert.Empty(next.Arranger.Missing);
            Assert.True(end < 1500);
            Assert.True(clock.ElapsedMilliseconds < 500);
            next.Arranger.Revert();
        });
    }

    internal static void Shuffle(MainWindowViewModel vm, HiddenWindow main, int seed, int count, Action<string> note, Action? wait = null)
    {
        MainWindow window = (MainWindow)main.Window;
        ShowEveryPage();
        ShowEveryPage(); // (a page can look different the second time)
        Control content = Content(main);
        string before = Picture(content);
        Dictionary<string, string> values = Values(vm);
        Random random = new(seed);
        List<Control> parts = PartsOfAllPages(content);
        Stopwatch start = Stopwatch.StartNew();
        vm.StartViewEditingCommand.Execute(null);
        note($"mode on in {start.ElapsedMilliseconds} ms");
        Assert.True(start.ElapsedMilliseconds < 2000);
        long slowest = 0;
        List<Control> movable = parts.Where(ViewParts.CanMove).ToList(), places = parts.Where(ViewParts.CanStandBeside).ToList();
        note($"parts {parts.Count}, movable {movable.Count}, places {places.Count}");
        Assert.True(movable.Count > 500);
        for (int i = 0; i < count; i++)
        {
            Control picked = movable[random.Next(movable.Count)];
            start.Restart();
            ViewPart part = window.Arranger.NameOf(picked)!;
            switch (random.Next(4))
            {
                case 0:
                    vm.ToggleHiddenPart(part);
                    break;
                case 1:
                    vm.ResizePart(part, random.Next(20, 800), random.Next(2) == 0 ? null : random.Next(20, 500));
                    break;
                default:
                    vm.MovePart(part, window.Arranger.NameOf(places[random.Next(places.Count)])!, (ViewSide)random.Next(4));
                    break;
            }
            slowest = Math.Max(slowest, start.ElapsedMilliseconds);
            if (i % 20 == 0)
            {
                vm.CurrentStage = Stages[random.Next(Stages.Length)];
                Settle();
            }
        }
        note($"slowest change {slowest} ms");
        Settle();
        string step = Picture(content);
        // One by one or all at once: the same window.
        window.Arranger.Revert();
        window.Arranger.Apply(vm.ViewChanges, editMode: true);
        Settle();
        Assert.Equal(step.Split('\n').Length, Picture(content).Split('\n').Length);
        Stopwatch clock = Stopwatch.StartNew();
        vm.EndViewEditingCommand.Execute(null);
        note($"{vm.ViewChanges.Count} changes put on in {clock.ElapsedMilliseconds} ms, not possible: {window.Arranger.Missing.Count}");
        Assert.True(clock.ElapsedMilliseconds < 15000);
        Assert.True(window.Arranger.Missing.Count < vm.ViewChanges.Count / 3);
        Settle();
        string once = Picture(content);
        Assert.NotEqual(before, once);
        vm.CurrentStage = UiStage.Settings;
        vm.ResetMyViewCommand.Execute(null);
        // (a page takes its sizes again when it is shown: the Layout page's device card shows its arrow by the height)
        ShowEveryPage();
        Assert.Equal(before, Picture(content));
        Dictionary<string, string> after = Values(vm);
        List<string> differs = values.Where(v => after[v.Key] != v.Value).Select(v => v.Key + ": " + v.Value + " -> " + after[v.Key]).ToList();
        Assert.True(differs.Count == 0, string.Join("\n", differs));
        Assert.Empty(content.GetLogicalDescendants().OfType<PlacedGroup>());

        void ShowEveryPage()
        {
            foreach (UiStage stage in Stages.Append(UiStage.Settings))
            {
                vm.CurrentStage = stage;
                Settle();
            }
        }

        // Also what the pages load by themselves after they open.
        void Settle()
        {
            wait?.Invoke();
            main.Settle();
        }
    }

    // The settings of the view model the controls are bound to.
    private static Dictionary<string, string> Values(MainWindowViewModel vm)
    {
        Dictionary<string, string> values = [];
        foreach (System.Reflection.PropertyInfo p in typeof(MainWindowViewModel).GetProperties().Where(p => p.CanWrite && p.CanRead && p.GetIndexParameters().Length == 0))
        {
            if (p.Name is nameof(MainWindowViewModel.StatusText) or nameof(MainWindowViewModel.CurrentStage) or "OutputText" or "LastRunDuration" || !(p.PropertyType.IsPrimitive || p.PropertyType.IsEnum || p.PropertyType == typeof(string) || p.PropertyType == typeof(decimal) || p.PropertyType == typeof(object)))
                continue;
            values[p.Name] = p.GetValue(vm)?.ToString() ?? "(null)";
        }
        values["relation"] = vm.SelectedRelation?.Name ?? "(null)";
        values["bind"] = vm.SelectedBind?.RelationName ?? "(null)";
        values["lists"] = vm.Relations.Count + "/" + vm.Binds.Count;
        return values;
    }

    // Where a dragged part lands: at the side of the part under the pointer that is nearest to it.
    [Fact]
    public void Drag_LandsAtTheNearestSide()
    {
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm();
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            MainWindow window = (MainWindow)main.Window;
            vm.CurrentStage = UiStage.Settings;
            foreach (SettingsSectionItem section in vm.SettingsSections)
                section.IsExpanded = section.Id is "tours";
            vm.MoveSettingsSection(vm.FindSettingsSection("tours")!, 0);
            vm.StartViewEditingCommand.Execute(null);
            main.Settle();
            Control Run(System.Windows.Input.ICommand command) => Content(main).GetVisualDescendants().OfType<Avalonia.Controls.Button>().Last(b => b.Command == command && b.IsEffectivelyVisible);
            Control import = Run(vm.ResetToursCommand), change = Run(vm.OpenWelcomeCommand);
            Point left = import.TranslatePoint(new Point(8, import.Bounds.Height / 2), window.ViewEditLayer)!.Value;
            Point below = import.TranslatePoint(new Point(import.Bounds.Width / 2, import.Bounds.Height - 7), window.ViewEditLayer)!.Value;
            Assert.Same(import, window.ViewEditLayer.PartsUnder(left).First());
            Assert.Equal((import, ViewSide.Left), window.ViewEditLayer.DropAt(change, left));
            Assert.Equal((import, ViewSide.Bottom), window.ViewEditLayer.DropAt(change, below));
            // Not into itself.
            Assert.NotEqual(import, window.ViewEditLayer.DropAt(import, left)?.Target);
            // The group around a button.
            Assert.IsType<WrapPanel>(ViewEditLayer.LargerThan(import));
            window.ViewEditLayer.Drop(change, import, ViewSide.Right);
            main.Settle();
            WrapPanel bar = (WrapPanel)import.Parent!;
            Assert.Equal(bar.Children.IndexOf(import) + 1, bar.Children.IndexOf(change));
            // Esc: the choice first, then the mode.
            window.ViewEditLayer.Choose(import);
            Assert.True(window.ViewEditLayer.ClearChoice());
            Assert.False(window.ViewEditLayer.ClearChoice());
        });
    }

    // A view made in English finds the same parts in another language.
    [Fact]
    public void AView_WorksInAnotherLanguage()
    {
        AvaloniaRenderThread.Run(() =>
        {
            string before = JoyPro.Gui.Localization.Loc.Current.Code;
            try
            {
                using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = Vm() }, new Size(1400, 900));
                main.Settle();
                List<Control> parts = PartsOfAllPages(Content(main));
                List<string> english = parts.Select(p => ViewParts.Describe(p)!.Key).ToList();
                JoyPro.Gui.Localization.Loc.SetLanguage("de");
                main.Settle();
                List<string> german = PartsOfAllPages(Content(main)).Select(p => ViewParts.Describe(p)!.Key).ToList();
                output.WriteLine("replaced: " + string.Join("; ", parts.Where(p => ViewParts.Describe(p) == null).Select(p => p.GetType().Name + " " + ViewParts.GetEnglish(p)).Take(12)));
                Assert.Equal(english, german);
            }
            finally
            {
                JoyPro.Gui.Localization.Loc.SetLanguage(before);
            }
        });
    }

    // JOYPRO_MYVIEW_OUT: pictures of the mode and the section to look at.
    [Fact]
    public void Render_TheModeAndTheSection()
    {
        if (Environment.GetEnvironmentVariable("JOYPRO_MYVIEW_OUT") is not { Length: > 0 } outDir)
            return;
        Directory.CreateDirectory(outDir);
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = Vm();
            using HiddenWindow main = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1400, 900));
            MainWindow window = (MainWindow)main.Window;
            Control Named(string name) => Content(main).GetLogicalDescendants().OfType<Control>().First(c => c.Name == name);
            vm.CurrentStage = UiStage.Settings;
            foreach (SettingsSectionItem section in vm.SettingsSections)
                section.IsExpanded = section.Id is MainWindowViewModel.MyViewSectionId or "views";
            vm.MoveSettingsSection(vm.FindSettingsSection("views")!, 0);
            vm.MoveSettingsSection(vm.FindSettingsSection(MainWindowViewModel.MyViewSectionId)!, 0);
            main.Settle();
            Save("section-empty");
            vm.StartViewEditingCommand.Execute(null);
            main.Settle();
            window.ViewEditLayer.Place();
            Save("mode-start");
            window.ViewEditLayer.Choose(Named("CheckInOwnWindowBox"));
            window.ViewEditLayer.HideChosen();
            main.Settle();
            window.ViewEditLayer.Place();
            Save("mode-hidden");
            window.ViewEditLayer.Drop(Named("MinimalistModeBox"), Named("RelationWindowsModeBox"), ViewSide.Left);
            window.ViewEditLayer.Drop(Named("RelationWindowsModeBox"), (Control)Named("ProfileHeaderGrid").Parent!, ViewSide.Right);
            window.ViewEditLayer.Choose(Named("MinimalistModeBox"));
            main.Settle();
            window.ViewEditLayer.Place();
            Save("mode-moved");
            vm.EndViewEditingCommand.Execute(null);
            main.Settle();
            Save("section-changed");
            vm.CurrentStage = UiStage.Binds;
            vm.StartViewEditingCommand.Execute(null);
            main.Settle();
            List<Control> parts = Content(main).GetVisualDescendants().OfType<Control>().Where(c => c is Button && ViewParts.IsPart(c) && c.IsEffectivelyVisible && ViewParts.Describe(c)!.Area == "binds" && ViewParts.CanMove(c)).ToList();
            window.ViewEditLayer.ShowDragForTests(parts[0], parts[^1], ViewSide.Left);
            main.Settle();
            Save("mode-drag");

            void Save(string name)
            {
                using RenderTargetBitmap bitmap = main.Render();
                bitmap.Save(Path.Combine(outDir, name + ".png"));
            }
        });
    }
}
