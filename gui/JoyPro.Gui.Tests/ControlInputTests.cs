using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// One number, one control (issue #50): the units of a set that reports as one device do not share numbers, and an input on
// the wrong control gets its own number, goes to another control or comes off.
[SupportedOSPlatform("windows")]
public sealed class ControlInputTests : IDisposable
{
    private const string Set = "winwing-ufc1-hud1", Device = "CarrierAce UFC + CarrierAce HUD {00000000-0000-0000-0000-00000000000c}";
    private readonly string data = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "control-input-" + Guid.NewGuid().ToString("N"));
    private readonly string? before = Environment.GetEnvironmentVariable("JOYPRO_DATA_DIR");

    public ControlInputTests()
    {
        Directory.CreateDirectory(data);
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", data);
        DeviceReferenceService.CatalogFolderOverride = () => DeviceReferenceTests.ShippedCatalog;
        DeviceReferenceService.Reload();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("JOYPRO_DATA_DIR", before);
        DeviceReferenceService.CatalogFolderOverride = () => null;
        DeviceReferenceService.Reload();
        Directory.Delete(data, recursive: true);
    }

    private static DeviceReferenceViewModel Show(string model)
    {
        DeviceReferenceViewModel vm = new() { VendorPhotosEnabled = false };
        AvaloniaRenderThread.Wait(vm.ShowModelAsync(model, Device));
        return vm;
    }

    // Every shipped set: a part of one unit is never a part of another one too.
    [Fact]
    public void TheUnitsOfASet_ShareNoNumber()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        List<string> shared = [];
        foreach (RefDevice set in catalog.Devices.Where(d => d.Combines.Count > 0))
        {
            List<RefDevice> units = set.Combines.Select(id => catalog.Find(id)!).ToList();
            foreach (Func<RefDevice, List<RefControl>> list in new Func<RefDevice, List<RefControl>>[] { d => d.Axes, d => d.Controls })
            {
                // In every set: no name twice for things with different labels (a detent both halves of a throttle report is one).
                shared.AddRange(list(set).GroupBy(c => c.Control, StringComparer.OrdinalIgnoreCase).Where(g => g.Select(c => c.Label).Distinct().Count() > 1).Select(g => set.Id + ": " + g.Key));
                if (!units.SelectMany(list).Select(DeviceCatalog.KindAndLabel).SequenceEqual(list(set).Select(DeviceCatalog.KindAndLabel)))
                    continue;
                int at = 0;
                List<HashSet<string>> parts = [];
                foreach (RefDevice unit in units)
                {
                    parts.Add(list(set).Skip(at).Take(list(unit).Count).Select(c => DeviceVocabulary.ElementOf(c.Control)).ToHashSet(StringComparer.OrdinalIgnoreCase));
                    at += list(unit).Count;
                }
                for (int i = 0; i < parts.Count; i++)
                    for (int j = i + 1; j < parts.Count; j++)
                        shared.AddRange(parts[i].Intersect(parts[j]).Select(p => set.Id + ": " + p));
            }
        }
        Assert.Empty(shared);
        DeviceSchematic drawing = DeviceReferenceService.Schematic(catalog.Find(Set)!);
        Assert.NotEqual(drawing.Markers.Single(m => m.Inputs.Any(i => i.Name == "COMM 1 channel knob")).Number, drawing.Markers.Single(m => m.Inputs.Any(i => i.Name == "BAL")).Number);
    }

    // A definition saved before 2.8 has the old shared names: read again, its knobs are apart, with the inputs the user set.
    [Fact]
    public void ASavedDefinition_WithSharedNumbers_IsSeparated()
    {
        DeviceCatalog catalog = DeviceReferenceService.Catalog;
        RefDevice own = catalog.Find(Set)!.Clone();
        List<RefDevice> units = own.Combines.Select(id => catalog.Find(id)!).ToList();
        List<RefControl> oldAxes = units.SelectMany(u => u.Axes).ToList(), oldControls = units.SelectMany(u => u.Controls).ToList();
        for (int i = 0; i < own.Axes.Count; i++)
            own.Axes[i].Control = oldAxes[i].Control;
        for (int i = 0; i < own.Controls.Count; i++)
            own.Controls[i].Control = oldControls[i].Control;
        own.Axes.Single(a => a.Label == "COMM 1 channel knob").Input = "JOY_BTN30";
        own.Controls.Add(new RefControl { Input = "JOY_BTN90", Control = "panel.button.60", Label = "Mine", Type = "momentary" });
        DeviceReferenceService.SaveUserDefinition(own);

        RefDevice read = DeviceReferenceService.Catalog.Find(Set)!;
        Assert.Equal("user", read.Origin);
        Assert.Equal("JOY_BTN30", read.Axes.Single(a => a.Label == "COMM 1 channel knob").Input);
        Assert.NotEqual(read.Axes.Single(a => a.Label == "COMM 1 channel knob").Control, read.Axes.Single(a => a.Label == "BAL").Control);
        Assert.Equal("panel.button.60", read.Controls.Single(c => c.Input == "JOY_BTN90").Control);
    }

    [Fact]
    public void AnInput_GetsItsOwnNumber_Moves_AndComesOff()
    {
        AvaloniaRenderThread.Run(() =>
        {
            // The report: three different things on one control.
            RefDevice own = DeviceReferenceService.Catalog.Find(Set)!.Clone();
            string knob = own.Axes.Single(a => a.Label == "COMM 1 channel knob").Control;
            own.Axes.Single(a => a.Label == "COMM 1 channel knob").Input = "JOY_BTN30";
            own.Axes.Add(new RefControl { Input = "JOY_RX", Control = knob, Label = string.Empty, Type = "analog" });
            DeviceReferenceService.SaveUserDefinition(own);
            DeviceReferenceViewModel vm = Show(Set);
            vm.SetBindings(new Dictionary<string, string> { ["JOY_BTN30"] = "Radio 1 channel" });
            ReferenceLegendRow Row(string input) => vm.Legend.Single(r => r.Input == input);
            Assert.Equal(Row("JOY_BTN30").Marker, Row("JOY_RX").Marker);

            // A number of its own, with the bind and the other row as they were.
            vm.SelectedLegendRow = Row("JOY_RX");
            Assert.True(vm.SeparateInputCommand.CanExecute(null));
            vm.SeparateInputCommand.Execute(null);
            Assert.NotEqual(Row("JOY_BTN30").Number, Row("JOY_RX").Number);
            Assert.Equal(Row("JOY_RX"), vm.SelectedLegendRow);
            Assert.False(vm.SeparateInputCommand.CanExecute(null));
            Assert.Equal("Radio 1 channel", Row("JOY_BTN30").Command);

            // To the control that waits for its input: BAL has it, the old control is empty again.
            vm.SelectedInputTarget = vm.InputTargets.Single(t => t.Waiting?.Label == "BAL");
            vm.MoveInputCommand.Execute(null);
            Assert.Equal("BAL", Row("JOY_RX").Name);
            Assert.Single(vm.Model!.AllControls, c => c.Input == "JOY_RX");

            // To a control that has inputs already: beside them.
            vm.SelectedInputTarget = vm.InputTargets.First(t => t.Part == Row("JOY_BTN2").Marker.Id);
            Assert.Null(vm.SelectedInputTarget.Waiting);
            vm.MoveInputCommand.Execute(null);
            Assert.Equal(Row("JOY_BTN2").Marker, Row("JOY_RX").Marker);

            // Off: the knob stays without an input, the bind stays in the profile (the input shows among the others).
            vm.SelectedLegendRow = Row("JOY_BTN30");
            vm.ReleaseInputCommand.Execute(null);
            Assert.Contains(vm.Legend, r => !r.HasInput && r.Name == "COMM 1 channel knob");
            Assert.Equal("Radio 1 channel", Row("JOY_BTN30").Command);
            Assert.Contains("JOY_BTN30", vm.BoundStandIns);

            // And back on it.
            vm.SelectedLegendRow = Row("JOY_BTN30");
            vm.SelectedInputTarget = vm.InputTargets.Single(t => t.Waiting?.Label == "COMM 1 channel knob");
            vm.MoveInputCommand.Execute(null);
            Assert.Equal("COMM 1 channel knob", Row("JOY_BTN30").Name);

            // All of it is kept.
            DeviceReferenceViewModel again = Show(Set);
            Assert.Equal("COMM 1 channel knob", again.Legend.Single(r => r.Input == "JOY_BTN30").Name);
            Assert.Equal(again.Legend.Single(r => r.Input == "JOY_BTN2").Marker, again.Legend.Single(r => r.Input == "JOY_RX").Marker);
        });
    }

    // A stick's hat: a direction alone on a number of its own, the rest of the hat stays together.
    [Fact]
    public void AHatDirection_GetsItsOwnNumber()
    {
        AvaloniaRenderThread.Run(() =>
        {
            DeviceReferenceViewModel vm = Show("thrustmaster-warthog-stick");
            ReferenceLegendRow up = vm.Legend.First(r => r.Marker.Type == "hat" && r.HasInput);
            string input = up.Input, name = up.Name, hat = up.Marker.Id;
            int others = vm.Legend.Count(r => r.Marker == up.Marker) - 1;
            vm.SelectedLegendRow = up;
            vm.SeparateInputCommand.Execute(null);
            ReferenceLegendRow own = vm.Legend.Single(r => r.Input == input);
            Assert.NotEqual(hat, own.Marker.Id);
            Assert.Equal(name, own.Name);
            Assert.True(vm.Legend.Count(r => r.Marker.Id == hat) >= others);
        });
    }

    // The box above the legend: there for the selected row, nothing cut off; a picture in English and German when
    // JOYPRO_CONTROL_RENDER_OUT names a folder.
    [Fact]
    public void TheLegendBox_ShowsForTheSelectedRow()
    {
        string? render = Environment.GetEnvironmentVariable("JOYPRO_CONTROL_RENDER_OUT");
        AvaloniaRenderThread.Run(() =>
        {
            string work = Path.Combine(data, "layout"), language = Localization.Loc.Current.Code;
            Directory.CreateDirectory(work);
            try
            {
                foreach (string lang in new[] { "en", "de" })
                {
                    Localization.Loc.SetLanguage(lang);
                    MainWindowViewModel vm = AvaloniaRenderThread.Wait(LayoutRedesignRenderTests.CreateLoadedVmAsync(new LayoutRedesignRenderTests.LayoutFakeEngine(LayoutRedesignRenderTests.ResolvePicture(work), work), work));
                    AvaloniaRenderThread.Wait(LayoutRedesignRenderTests.LayoutPages.ShowAsync(vm, "view"));
                    AvaloniaRenderThread.Wait(vm.DeviceReference.ShowModelAsync(Set, Device));
                    using HiddenWindow window = HiddenWindow.Create(new Views.MainWindow { DataContext = vm }, new Size(1500, 1500));
                    window.Settle();
                    Control box = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window.Page).OfType<Control>().First(c => c.Name == "LegendInputBox");
                    vm.DeviceReference.SelectedLegendRow = null;
                    window.Settle();
                    Assert.False(box.IsEffectivelyVisible);
                    vm.DeviceReference.SelectedLegendRow = vm.DeviceReference.Legend.First(r => r.Input == "JOY_BTN2");
                    window.Settle();
                    Assert.True(box.IsEffectivelyVisible);
                    Assert.True(vm.DeviceReference.InputTargets.Count > 20);
                    if (!string.IsNullOrWhiteSpace(render))
                    {
                        Directory.CreateDirectory(render);
                        using RenderTargetBitmap bitmap = window.Render();
                        bitmap.Save(Path.Combine(render, "control-" + lang + ".png"));
                    }
                    vm.StopGameConfigWatcher();
                }
            }
            finally
            {
                Localization.Loc.SetLanguage(language);
            }
        });
    }
}
