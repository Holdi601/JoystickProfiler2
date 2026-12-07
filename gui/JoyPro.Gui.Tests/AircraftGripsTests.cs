using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Tests.QualityGate;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.7) A grip per aircraft and the devices only in the binds, with the real engine on a tester's pit
// (engine\tests\fixtures\setupwizard\grips-rogue-tm.tsv: a Thrustmaster Warthog base that takes the F-16C Viper and the
// F/A-18C Hornet add-on grips, with MOZA, WinWing and Simgears panels):
// - the Setup wizard's plan puts the F-16C on the Viper grip and the F/A-18C on the Hornet grip, apply keeps the answer
//   in the profile and it survives a restart; the Layout page, Where is what and the cheat sheets show each aircraft's
//   grip; the picker's "for this aircraft only / for all aircraft";
// - Expand maps the F-16C's binds to the F/A-18C on its other grip by function and control role, never by number, and
//   never changes the F-16C's binds;
// - Settings > Devices groups the devices that are only in the binds (panels unplugged), removes them in one step and
//   Undo restores the profile byte for byte;
// - on the tester's pit of report 277 (setupwizard\report277-rogue.tsv: FSSB R3 with Tianhang grips, which reports 64
//   buttons with any grip) a grip for the only aircraft plans exactly like the same grip on the base, two aircraft on two
//   grips plan the same either way, and no spare input of the base gets a function.
// Offscreen pictures (1280x800 and 1920x1080, Light and Dark) when JOYPRO_GRIPS_RENDER_OUT names a folder.
[SupportedOSPlatform("windows")]
[Collection("EngineServer")]
public sealed class AircraftGripsTests
{
    private const string Base = "Joystick - HOTAS Warthog {0C5B2A10-7D7A-11f1-8001-444553540000}";
    private const string Viper = "thrustmaster-f16c-viper-grip";
    private const string Hornet = "thrustmaster-fa18c-hornet-grip";

    // An aircraft without an answer on a base whose grip is known only per aircraft (after "For the F-16C only") flies
    // the grip known there, as the engine plans it (EngineAircraftGrips.Assumed); the base's answer and "Always" first.
    [Fact]
    public void AnAircraftWithoutAnAnswer_FliesTheGripKnownOnTheBase()
    {
        List<AircraftGripEntry> f16Only = [new(Base, "F-16C_50", Viper, string.Empty)];
        Assert.Equal(Viper, MainWindowViewModel.GripForAircraft(f16Only, Base, "FA-18C_hornet", null));
        Assert.Equal(Viper, MainWindowViewModel.GripForAircraft(f16Only, Base, "F-16C_50", null));
        Assert.Equal(Hornet, MainWindowViewModel.GripForAircraft(f16Only, Base, "FA-18C_hornet", Hornet));
        Assert.Null(MainWindowViewModel.GripForAircraft(f16Only, Base, null, null));
        Assert.Equal(Hornet, MainWindowViewModel.GripForAircraft([.. f16Only, new(Base, "*", Hornet, string.Empty)], Base, "FA-18C_hornet", null));
        // (several grips known: the one most aircraft fly, the same count the first by name)
        List<AircraftGripEntry> two = [new(Base, "F-16C_50", Viper, string.Empty), new(Base, "F-14B", Viper, string.Empty), new(Base, "FA-18C_hornet", Hornet, string.Empty)];
        Assert.Equal(Viper, MainWindowViewModel.GripForAircraft(two, Base, "A-10C_2", null));
        Assert.Equal(Viper, MainWindowViewModel.GripForAircraft(two.Skip(1).ToList(), Base, "A-10C_2", null));   // (one each: "...-f16c-..." before "...-fa18c-...")
        Assert.Equal(Hornet, MainWindowViewModel.GripForAircraft([.. two, new(Base, "AV8BNA", Hornet, string.Empty), new(Base, "F-14A-135-GR", Hornet, string.Empty)], Base, "A-10C_2", null));
    }

    [Fact]
    public void EachAircraftFliesItsOwnGrip_PicturesFollow_AndTheChoiceSurvivesARestart()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips", "grips-rogue-tm.tsv", (root, render) =>
        {
            string profile = Path.Combine(root, "Two grips.pr0file");
            string plan = Path.Combine(root, "plan.json");
            Run(engine, ["profile", "new", profile]);
            Run(engine, ["--profile", profile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50,FA-18C_hornet", "--priorities", "F-16C_50|FA-18C_hornet",
                "--grip", Base + "=" + Viper, "--grip", Base + "@FA-18C_hornet=" + Hornet, "--out-plan", plan]);

            // The plan: the F/A-18C is planned with the Hornet grip's inputs, the F-16C with the Viper's.
            using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(plan)))
            {
                JsonElement own = Assert.Single(doc.RootElement.GetProperty("AircraftGrips").EnumerateArray());
                Assert.Equal(Hornet, own.GetProperty("Grip").GetString());
                Assert.Equal(["FA-18C_hornet"], own.GetProperty("Aircraft").EnumerateArray().Select(a => a.GetString()));
                HashSet<string> hornetInputs = own.GetProperty("Inputs").EnumerateArray().Select(i => i.GetProperty("Input").GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
                Assert.Equal(Hornet, doc.RootElement.GetProperty("GripAnswers").GetProperty(Base + "@FA-18C_hornet").GetString());
                List<JsonElement> stick = doc.RootElement.GetProperty("Relations").EnumerateArray()
                    .Where(r => r.GetProperty("Device").GetString() == Base && !r.GetProperty("Removed").GetBoolean()).ToList();
                List<string> Planes(JsonElement r) => r.GetProperty("Aircraft").EnumerateArray().Select(a => a.GetString()!).ToList();
                List<JsonElement> hornetOnly = stick.Where(r => Planes(r).SequenceEqual(["FA-18C_hornet"])).ToList();
                List<JsonElement> viperOnly = stick.Where(r => Planes(r).SequenceEqual(["F-16C_50"])).ToList();
                Assert.NotEmpty(hornetOnly);
                Assert.NotEmpty(viperOnly);
                // The F/A-18C's own relations are on the Hornet grip's controls, named as that grip names them.
                Assert.All(hornetOnly, r => Assert.Contains(r.GetProperty("Input").GetString()!, hornetInputs));
                Assert.Contains(hornetOnly, r => r.GetProperty("Input").GetString() == "JOY_BTN7" && r.GetProperty("Label").GetString() == "SENSOR CONTROL");
                // The F-16C: the TMS hat of the Viper grip on the same button.
                Assert.Contains(viperOnly, r => r.GetProperty("Input").GetString() == "JOY_BTN7" && r.GetProperty("Control").GetString() == "stick.hat.tms.up");
            }
            Run(engine, ["--profile", profile, "setup", "apply", "--plan", plan]);
            string grips = Run(engine, ["--profile", profile, "devices", "grips", "list"]);
            List<AircraftGripEntry> kept = MainWindowViewModel.ParseAircraftGrips(grips);
            Assert.Contains(kept, e => e.Device == Base && e.Aircraft == "FA-18C_hornet" && e.Grip == Hornet);

            // Where is what: each aircraft shows its grip.
            Assert.Equal(Hornet, PreviewModel(engine, profile, root, "FA-18C_hornet"));
            Assert.Equal(Viper, PreviewModel(engine, profile, root, "F-16C_50"));

            // The cheat sheets: the F/A-18C's page draws the Hornet grip (the profile's answer) next to the Viper's.
            string sheet = Path.Combine(root, "viper-sheet.json");
            Run(engine, ["layout", "callouts", "--model", Viper, "--save", sheet]);
            string sheets = Path.Combine(root, "sheets");
            Run(engine, ["--profile", profile, "layout", "render", "--layout-map", Base + "=" + sheet, "--device", Base, "--game", "DCS", "--planes", "F-16C_50,FA-18C_hornet",
                "--path", sheets]);
            string hornetPage = Directory.GetFiles(Path.Combine(sheets, "DCS", "FA-18C_hornet"), "*.png").Single();
            string viperPage = Directory.GetFiles(Path.Combine(sheets, "DCS", "F-16C_50"), "*.png").Single();
            Assert.NotEqual(File.ReadAllBytes(viperPage), File.ReadAllBytes(hornetPage));
            string drawing = Path.Combine(Path.GetTempPath(), "JoyPro2", "grip-layouts", Hornet + ".json");
            Assert.True(File.Exists(drawing), drawing);
            Assert.Contains("\"" + Hornet + "\"", File.ReadAllText(drawing), StringComparison.Ordinal);

            DeviceReferenceService.SetGrip(Base, Viper);
            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.RefreshDevicesCommand.ExecuteAsync(null));
                Assert.Contains(vm.AircraftGrips, e => e.Aircraft == "FA-18C_hornet" && e.Grip == Hornet);
                Assert.Equal(Hornet, vm.GripForAircraft(Base, "FA-18C_hornet"));
                Assert.Equal(Viper, vm.GripForAircraft(Base, "DCS:F-16C_50"));
                // The cheat sheets get the sheet of an aircraft's grip only after the Layout page showed it.
                Assert.Empty(vm.AircraftLayoutMapArguments([Base]));

                // The Layout page: the base with the grip of the aircraft shown.
                AvaloniaRenderThread.Wait(vm.ShowDeviceReferenceForAsync(Base));
                Assert.Equal(Viper, vm.DeviceReference.Model!.Id);
                vm.SelectedCalloutPreview = "DCS · FA-18C_hornet";
                AvaloniaRenderThread.Wait(vm.ShowGripOfShownAircraftAsync());
                Assert.Equal(Hornet, vm.DeviceReference.Model!.Id);
                Assert.True(vm.LayoutAircraftHasOwnGrip);
                Assert.True(vm.ShowLayoutGripScope);
                vm.SelectedCalloutPreview = "DCS · F-16C_50";
                AvaloniaRenderThread.Wait(vm.ShowGripOfShownAircraftAsync());
                Assert.Equal(Viper, vm.DeviceReference.Model!.Id);
                Assert.False(vm.LayoutAircraftHasOwnGrip);

                // "For the F-16C_50 only": kept in the profile, the base's grip stays.
                RefDevice hornet = DeviceReferenceService.Catalog.Find(Hornet)!;
                RefDevice viper = DeviceReferenceService.Catalog.Find(Viper)!;
                vm.LayoutGripThisAircraftOnly = true;
                AvaloniaRenderThread.Wait(vm.OnLayoutGripChosenAsync(Base, hornet));
                Assert.Contains(vm.AircraftGrips, e => e.Aircraft == "F-16C_50" && e.Grip == Hornet);
                Assert.Equal(Viper, DeviceReferenceService.GripOf(Base));
                // "Use the grip of all aircraft": forgotten again.
                AvaloniaRenderThread.Wait(vm.UseAllAircraftGripCommand.ExecuteAsync(null));
                Assert.False(vm.AircraftGrips.Any(e => e.Aircraft == "F-16C_50"), "status: " + vm.StatusText + " | device: " + vm.DeviceReference.DeviceName);
                // "For all aircraft": the base's grip; the F/A-18C keeps its own.
                vm.LayoutGripForAllAircraft = true;
                AvaloniaRenderThread.Wait(vm.OnLayoutGripChosenAsync(Base, hornet));
                Assert.Equal(Hornet, DeviceReferenceService.GripOf(Base));
                Assert.Contains(vm.AircraftGrips, e => e.Aircraft == "FA-18C_hornet");
                AvaloniaRenderThread.Wait(vm.OnLayoutGripChosenAsync(Base, viper));
                Assert.Equal(Viper, DeviceReferenceService.GripOf(Base));

                // The picture (last: the Layout page shown picks a device of its own).
                if (!string.IsNullOrWhiteSpace(render))
                {
                    vm.CurrentStage = UiStage.Layout;
                    AvaloniaRenderThread.Wait(vm.ShowDeviceReferenceForAsync(Base));
                    vm.SelectedCalloutPreview = "DCS · FA-18C_hornet";
                    AvaloniaRenderThread.Wait(vm.ShowGripOfShownAircraftAsync());
                    Assert.Equal(Hornet, vm.DeviceReference.Model!.Id);
                    RenderMain(vm, render, "layout-hornet", UiStage.Layout);
                }
            });

            // A restart: the profile still says the F/A-18C flies the Hornet grip.
            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel again = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(again.RefreshDevicesCommand.ExecuteAsync(null));
                Assert.Equal(Hornet, again.GripForAircraft(Base, "FA-18C_hornet"));
                Assert.Equal(Viper, again.GripForAircraft(Base, "F-16C_50"));
            });
        });
    }

    [Fact]
    public void SetupWizardAsksWhichGripEachAircraftIsFlownWith()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips-wizard", "grips-rogue-tm.tsv", (root, render) =>
        {
            string profile = Path.Combine(root, "New pit.pr0file");
            Run(engine, ["profile", "new", profile]);
            DeviceReferenceService.SetGrip(Base, Viper);
            List<List<string>> calls = [];
            async Task<EngineCommandResult?> RunEngine(IReadOnlyList<string> args, bool includeProfile, bool mutatesProfile, string label, bool quiet)
            {
                List<string> all = ["--status", "false", "--benchmark", "false", "--load-corrections", "false", .. includeProfile ? new[] { "--profile", profile } : [], .. args];
                lock (calls)
                    calls.Add([.. args]);
                return await new EngineCliClient().RunProcessAsync(engine, all, new EngineRunOptions(), CancellationToken.None);
            }

            AvaloniaRenderThread.Run(() =>
            {
                SetupWizardViewModel vm = new(RunEngine, [new SetupGameChoice("DCS", "DCS World", true)], workFolder: Path.Combine(root, "wizard"));
                AvaloniaRenderThread.Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.IsDevicesStep, vm.Status);
                // "I swap grips on this base between aircraft": offered for the base that takes several grips, unticked.
                SetupDeviceItem baseRow = vm.Devices.Single(d => d.Device.Device == Base);
                Assert.True(baseRow.CanSwapGrips);
                Assert.False(baseRow.SwapsGrips);
                Assert.All(vm.Devices.Where(d => !d.CanSwapGrips), d => Assert.False(d.SwapsGrips));
                if (!string.IsNullOrWhiteSpace(render))
                    RenderWizard(vm, render, "wizard-devices-swap-off", "GripSwapBox");
                AvaloniaRenderThread.Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.IsPrioritiesStep, vm.Status);
                vm.AddPriority("F-16C_50");
                vm.AddPriority("FA-18C_hornet");
                // Unticked: no grip question per aircraft, no grip per aircraft in the plan (as with a base of one grip).
                Assert.DoesNotContain(vm.AircraftGripRows, r => r.Device == Base);
                if (!string.IsNullOrWhiteSpace(render))
                    RenderWizard(vm, render, "wizard-priorities-swap-off", "AircraftGripCard", visible: false);
                AvaloniaRenderThread.Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.HasPlan, vm.Status);
                List<string> single = calls.Last(c => c.Take(2).SequenceEqual(["setup", "plan"]));
                Assert.DoesNotContain(single.Select((a, i) => (a, i)).Where(p => p.a == "--grip" && p.i + 1 < single.Count).Select(p => single[p.i + 1]), g => g.Contains('@'));
                Assert.Contains("--grip", single);
                Assert.DoesNotContain(calls, c => c.Take(3).SequenceEqual(["devices", "grips", "swap"]));

                // Ticked: kept in the profile at once, the Priorities step asks per aircraft.
                vm.BackCommand.Execute(null);
                vm.BackCommand.Execute(null);
                Assert.True(vm.IsDevicesStep, vm.Status);
                baseRow = vm.Devices.Single(d => d.Device.Device == Base);
                baseRow.SwapsGrips = true;
                AvaloniaRenderThread.Wait(vm.GripSwapTask);
                Assert.Contains(Base, MainWindowViewModel.ParseGripSwapBases(GripsOnUi(engine, profile)));
                if (!string.IsNullOrWhiteSpace(render))
                    RenderWizard(vm, render, "wizard-devices-swap-on", "GripSwapBox");
                AvaloniaRenderThread.Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.IsPrioritiesStep, vm.Status);
                Assert.True(vm.Devices.Single(d => d.Device.Device == Base).SwapsGrips);
                // One question per aircraft for the Warthog base, the grip on the base picked already.
                List<SetupAircraftGripItem> rows = vm.AircraftGripRows.Where(r => r.Device == Base).ToList();
                Assert.Equal(["F-16C_50", "FA-18C_hornet"], rows.Select(r => r.Aircraft));
                Assert.All(rows, r => Assert.Equal(Viper, r.SelectedGrip?.Id));
                Assert.Contains("Which grip do you fly the", rows[1].Question, StringComparison.Ordinal);
                rows[1].SelectedGrip = rows[1].Grips.Single(g => g.Id == Hornet);
                if (!string.IsNullOrWhiteSpace(render))
                    RenderWizard(vm, render, "wizard-grips");

                // The plan is asked with the answer, and only with it (the F-16C row was not touched).
                AvaloniaRenderThread.Wait(vm.NextCommand.ExecuteAsync(null));
                Assert.True(vm.HasPlan, vm.Status);
                List<string> plan = calls.Last(c => c.Take(2).SequenceEqual(["setup", "plan"]));
                List<string> grips = plan.Select((a, i) => (a, i)).Where(p => p.a == "--grip" && p.i + 1 < plan.Count).Select(p => plan[p.i + 1]).ToList();
                Assert.Contains(Base + "@FA-18C_hornet=" + Hornet, grips);
                Assert.DoesNotContain(grips, g => g.StartsWith(Base + "@F-16C_50=", StringComparison.Ordinal));

                // "Always this grip": one click, one row for the base.
                vm.BackCommand.Execute(null);
                Assert.True(vm.IsPrioritiesStep);
                SetupAircraftGripItem hornetRow = vm.AircraftGripRows.Single(r => r.Device == Base && r.Aircraft == "FA-18C_hornet");
                Assert.Equal(Hornet, hornetRow.SelectedGrip?.Id);
                vm.AlwaysThisGripCommand.Execute(hornetRow);
                SetupAircraftGripItem always = Assert.Single(vm.AircraftGripRows, r => r.Device == Base);
                Assert.True(always.IsAlways);
                Assert.Equal(Hornet, always.SelectedGrip?.Id);
            });

            // A restart: a new wizard on the profile starts with the switch ticked; unticked, the rows go.
            AvaloniaRenderThread.Run(() =>
            {
                SetupWizardViewModel again = new(RunEngine, [new SetupGameChoice("DCS", "DCS World", true)], workFolder: Path.Combine(root, "wizard-again"));
                AvaloniaRenderThread.Wait(again.NextCommand.ExecuteAsync(null));
                Assert.True(again.IsDevicesStep, again.Status);
                SetupDeviceItem baseRow = again.Devices.Single(d => d.Device.Device == Base);
                Assert.True(baseRow.SwapsGrips);
                AvaloniaRenderThread.Wait(again.NextCommand.ExecuteAsync(null));
                again.AddPriority("F-16C_50");
                Assert.Contains(again.AircraftGripRows, r => r.Device == Base && r.Aircraft == "F-16C_50");
                again.BackCommand.Execute(null);
                baseRow = again.Devices.Single(d => d.Device.Device == Base);
                baseRow.SwapsGrips = false;
                AvaloniaRenderThread.Wait(again.GripSwapTask);
                Assert.DoesNotContain(again.AircraftGripRows, r => r.Device == Base);
                Assert.DoesNotContain(Base, MainWindowViewModel.ParseGripSwapBases(GripsOnUi(engine, profile)));
            });
        });
    }

    // A profile kept before the switch existed: a base with a grip of its own for an aircraft swaps grips (ticked);
    // the decision is the same in the app and the engine.
    [Fact]
    public void GripSwap_StartsTickedForAGripPerAircraft_ElseUnticked()
    {
        List<AircraftGripEntry> perAircraft = [new(Base, "FA-18C_hornet", Hornet, string.Empty)];
        Assert.True(MainWindowViewModel.SwapsGrips([], perAircraft, Base));
        Assert.False(MainWindowViewModel.SwapsGrips([], [new(Base, "*", Hornet, string.Empty)], Base));
        Assert.False(MainWindowViewModel.SwapsGrips([], [], Base));
        Assert.True(MainWindowViewModel.SwapsGrips([Base], [], Base));
        // (the same base under another name with the same GUID)
        Assert.True(MainWindowViewModel.SwapsGrips(["HOTAS Warthog {0C5B2A10-7D7A-11f1-8001-444553540000}"], [], Base));
        Assert.Equal([Base], MainWindowViewModel.ParseGripSwapBases("{\"Grips\":[],\"SwapBases\":[\"" + Base + "\"]}"));
        Assert.Empty(MainWindowViewModel.ParseGripSwapBases("{\"Grips\":[]}"));
        // Unticking keeps one grip: the base's, else "Always", else the one most aircraft flew.
        Assert.Equal(Viper, MainWindowViewModel.OneGripFor(perAircraft, Base, Viper));
        Assert.Equal(Hornet, MainWindowViewModel.OneGripFor(perAircraft, Base, null));
        Assert.Equal(Viper, MainWindowViewModel.OneGripFor([.. perAircraft, new(Base, "*", Viper, string.Empty)], Base, null));

        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips-swap-old", "grips-rogue-tm.tsv", (root, _) =>
        {
            string old = Path.Combine(root, "before the switch.pr0file");
            File.WriteAllText(old, "{\"Relations\":{},\"Binds\":{},\"AircraftGrips\":{\"" + Base + "@FA-18C_hornet\":\"" + Hornet + "\"}}");
            string output = Run(engine, ["--profile", old, "devices", "grips", "list"]);
            Assert.Contains(Base, MainWindowViewModel.ParseGripSwapBases(output));
            string plain = Path.Combine(root, "one grip.pr0file");
            Run(engine, ["profile", "new", plain]);
            Assert.Empty(MainWindowViewModel.ParseGripSwapBases(Run(engine, ["--profile", plain, "devices", "grips", "list"])));
        });
    }

    // The device page: the switch next to the base's grip picker, unticked by default (a grip picked is the base's grip for
    // every aircraft, no scope choice); ticked it survives a restart; unticked with grips per aircraft it asks first and
    // forgets them.
    [Fact]
    public void GripSwap_OnTheDevicePage_DefaultUnticked_KeptInTheProfile()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips-swap-page", "grips-rogue-tm.tsv", (root, render) =>
        {
            string profile = Path.Combine(root, "One grip.pr0file");
            Run(engine, ["profile", "new", profile]);
            DeviceReferenceService.SetGrip(Base, Viper);
            RefDevice hornet = DeviceReferenceService.Catalog.Find(Hornet)!;
            RefDevice viper = DeviceReferenceService.Catalog.Find(Viper)!;
            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.RefreshDevicesCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.ShowDeviceReferenceForAsync(Base));
                vm.SelectedCalloutPreview = "DCS · FA-18C_hornet";
                AvaloniaRenderThread.Wait(vm.ShowGripOfShownAircraftAsync());
                Assert.True(vm.ShowLayoutGripSwap);
                Assert.False(vm.LayoutSwapsGrips);
                Assert.False(vm.ShowLayoutGripScope);
                // A grip picked with an aircraft shown: the base's grip for every aircraft, as with one grip.
                vm.LayoutGripThisAircraftOnly = true;
                AvaloniaRenderThread.Wait(vm.OnLayoutGripChosenAsync(Base, hornet));
                Assert.Equal(Hornet, DeviceReferenceService.GripOf(Base));
                Assert.Empty(vm.AircraftGrips);
                AvaloniaRenderThread.Wait(vm.OnLayoutGripChosenAsync(Base, viper));
                Assert.Empty(vm.AircraftGripArguments());
                if (!string.IsNullOrWhiteSpace(render))
                    RenderLayoutSwap(vm, render, "layout-swap-off");

                // Ticked: kept in the profile, the scope choice shows.
                Assert.True(AvaloniaRenderThread.Wait(vm.SetGripSwapAsync(Base, true)), vm.StatusText);
                Assert.True(vm.SwapsGrips(Base));
                // (the rendered page above picked a device of its own: the base again, with the F/A-18C shown)
                AvaloniaRenderThread.Wait(vm.ShowDeviceReferenceForAsync(Base));
                vm.SelectedCalloutPreview = "DCS · FA-18C_hornet";
                AvaloniaRenderThread.Wait(vm.ShowGripOfShownAircraftAsync());
                Assert.True(vm.LayoutSwapsGrips, vm.DeviceReference.DeviceName);
                Assert.True(vm.ShowLayoutGripScope);
                if (!string.IsNullOrWhiteSpace(render))
                    RenderLayoutSwap(vm, render, "layout-swap-on");
            });

            // A restart: still ticked; a grip for the F/A-18C only; unticking asks, Cancel keeps it, Yes forgets it.
            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel again = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(again.RefreshDevicesCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(again.ShowDeviceReferenceForAsync(Base));
                Assert.True(again.LayoutSwapsGrips);
                again.SelectedCalloutPreview = "DCS · FA-18C_hornet";
                AvaloniaRenderThread.Wait(again.ShowGripOfShownAircraftAsync());
                again.LayoutGripThisAircraftOnly = true;
                AvaloniaRenderThread.Wait(again.OnLayoutGripChosenAsync(Base, hornet));
                Assert.Contains(again.AircraftGrips, e => e.Aircraft == "FA-18C_hornet" && e.Grip == Hornet);
                Assert.Equal(Viper, DeviceReferenceService.GripOf(Base));
                Assert.Contains(again.AircraftGripArguments(), a => a.Contains("@FA-18C_hornet=", StringComparison.Ordinal));

                again.ConfirmHandler = _ => Task.FromResult(false);
                Assert.False(AvaloniaRenderThread.Wait(again.SetGripSwapAsync(Base, false)));
                Assert.True(again.LayoutSwapsGrips);
                Assert.Contains(again.AircraftGrips, e => e.Aircraft == "FA-18C_hornet");
                again.ConfirmHandler = _ => Task.FromResult(true);
                Assert.True(AvaloniaRenderThread.Wait(again.SetGripSwapAsync(Base, false)), again.StatusText);
                Assert.Contains(again.AskedConfirmations, c => c.Title == "Use one grip for every aircraft?");
                Assert.False(again.LayoutSwapsGrips);
                Assert.False(again.ShowLayoutGripScope);
                Assert.DoesNotContain(again.AircraftGrips, e => e.Aircraft != MainWindowViewModel.AlwaysAircraft);
                Assert.Empty(again.AircraftGripArguments());
                Assert.Equal(Viper, again.GripForAircraft(Base, "FA-18C_hornet"));
            });
            Assert.Empty(MainWindowViewModel.ParseGripSwapBases(Run(engine, ["--profile", profile, "devices", "grips", "list"])));
        });
    }

    [Fact]
    public void TesterPit_AnAircraftsOwnGrip_PlansLikeTheBaseGrip_AndNoSpareInputGetsAFunction()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips-fssb", "report277-rogue.tsv", (root, render) =>
        {
            const string Fssb = "F-16C SSC";
            const string FssbDevice = "F-16C SSC {F7864510-7D7A-11f1-8037-444553540000}";
            const string F16Grip = "tianhang-f16-grip";
            const string Fa18Grip = "tianhang-fa18-grip";
            JsonDocument Plan(string name, string priorities, params string[] grips)
            {
                string file = Path.Combine(root, name + ".json");
                List<string> args = ["setup", "plan", "--games", "DCS", "--priorities", priorities, "--only-aircraft", priorities.Replace('>', ',').Replace('|', ','), "--modifiers", "1",
                    "--head-tracking", "yes", "--out-plan", file];
                foreach (string grip in grips)
                    args.AddRange(["--grip", grip]);
                Run(engine, args);
                return JsonDocument.Parse(File.ReadAllText(file));
            }

            // One aircraft: its own grip is the same as the grip on the base (same relations, inputs and modifiers).
            using (JsonDocument onBase = Plan("f16-base", "F-16C_50", Fssb + "=" + F16Grip))
            using (JsonDocument own = Plan("f16-own", "F-16C_50", Fssb + "@F-16C_50=" + F16Grip))
            {
                Assert.Equal(Assignments(onBase), Assignments(own));
                Assert.Equal(Modifiers(onBase), Modifiers(own));
                Dictionary<string, string> binds = Assignments(own);
                Assert.StartsWith("F-16C SSC {", binds["Fire gun"], StringComparison.Ordinal);
                Assert.Contains("|JOY_BTN5|", binds["Fire gun"], StringComparison.Ordinal);
                Assert.Contains("|JOY_BTN6|", binds["Weapon release"], StringComparison.Ordinal);
                Assert.Contains("|JOY_BTN1|", binds["Trigger: first stage"], StringComparison.Ordinal);
                NoSpareInput(onBase);
                NoSpareInput(own);
            }

            // The readers on the profiles of the two plans (the base's grip passed as the app passes it; the aircraft's own
            // grip kept in the profile): the F-16C's cheat sheet and the overview of the FSSB are the same pictures, Auto
            // Assign lays out the same, the Layout page shows the F-16 grip with the same binds.
            string baseProfile = Path.Combine(root, "base.pr0file");
            string ownProfile = Path.Combine(root, "own.pr0file");
            foreach ((string profile, string plan) in new[] { (baseProfile, "f16-base"), (ownProfile, "f16-own") })
            {
                Run(engine, ["profile", "new", profile]);
                Run(engine, ["--profile", profile, "setup", "apply", "--plan", Path.Combine(root, plan + ".json")]);
            }
            string gripSheet = Path.Combine(root, "grip-sheet.json");
            string bareSheet = Path.Combine(root, "bare-sheet.json");
            Run(engine, ["layout", "callouts", "--model", F16Grip, "--save", gripSheet]);
            Run(engine, ["layout", "callouts", "--model", "realsim-fssb-r3-ultra", "--save", bareSheet]);
            List<string> Pages(string profile, string sheet, string folder)
            {
                Run(engine, ["--profile", profile, "layout", "render", "--layout-map", FssbDevice + "=" + sheet, "--device", FssbDevice, "--game", "DCS", "--planes", "F-16C_50",
                    "--path", Path.Combine(root, folder)]);
                return [Directory.GetFiles(Path.Combine(root, folder, "DCS", "F-16C_50"), "*.png").Single(), Directory.GetFiles(Path.Combine(root, folder), "*.png").Single()];
            }
            List<string> basePages = Pages(baseProfile, gripSheet, "sheets-base");
            List<string> ownPages = Pages(ownProfile, bareSheet, "sheets-own");
            for (int i = 0; i < basePages.Count; i++)
            {
                if (render != null)
                {
                    Directory.CreateDirectory(render);
                    File.Copy(basePages[i], Path.Combine(render, "fssb-" + (i == 0 ? "f16c" : "overview") + "-base-grip.png"), overwrite: true);
                    File.Copy(ownPages[i], Path.Combine(render, "fssb-" + (i == 0 ? "f16c" : "overview") + "-own-grip.png"), overwrite: true);
                }
                Assert.True(File.ReadAllBytes(basePages[i]).AsSpan().SequenceEqual(File.ReadAllBytes(ownPages[i])), basePages[i] + " differs from " + ownPages[i]);
            }
            string Assign(string profile, params string[] grip)
            {
                string output = Run(engine, ["--profile", profile, "relations", "auto-assign", .. grip, "--max-modifiers", "1", "--overwrite", "--dry-run"]);
                using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(output));
                return doc.RootElement.GetProperty("Assignments").GetRawText();
            }
            Assert.Equal(Assign(baseProfile, "--grip", Fssb + "=" + F16Grip), Assign(ownProfile));
            // Expand to the F/A-18C, which has no answer ("For the F-16C only"): it flies the one grip known on the base, so
            // the same lines as with the grip on the base (gun, release, sensor select on the grip), and a warning says so.
            (List<string> Lines, List<string> Said) Expand(string profile, params string[] grip)
            {
                string file = Path.Combine(root, Path.GetFileNameWithoutExtension(profile) + "-expand.json");
                Run(engine, ["--profile", profile, "relations", "expand", "--target", "FA-18C_hornet", .. grip, "--out-plan", file, "--llm", "off"]);
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                return (doc.RootElement.GetProperty("Lines").EnumerateArray().Select(l => l.GetProperty("Kind").GetString() + "|" + l.GetProperty("Relation").GetString() + "|" +
                            l.GetProperty("Device").GetString() + "|" + l.GetProperty("Input").GetString() + "|" + l.GetProperty("Modifier").GetString()).OrderBy(l => l, StringComparer.Ordinal).ToList(),
                        doc.RootElement.GetProperty("Warnings").EnumerateArray().Select(w => w.GetString()!).Where(w => w.Contains("no grip was picked for it", StringComparison.Ordinal)).ToList());
            }
            (List<string> expandBase, List<string> saidBase) = Expand(baseProfile, "--grip", Fssb + "=" + F16Grip);
            (List<string> expandOwn, List<string> saidOwn) = Expand(ownProfile);
            Assert.Equal(expandBase, expandOwn);
            Assert.Empty(saidBase);
            Assert.Contains("F/A-18C", Assert.Single(saidOwn), StringComparison.Ordinal);
            Assert.Contains(expandOwn, l => l.StartsWith("join|Fire gun|F-16C SSC {", StringComparison.Ordinal) && l.Contains("|JOY_BTN5|", StringComparison.Ordinal));
            // The Layout page with the F-16C shown: the F-16 grip with the same binds either way.
            {
                Dictionary<string, string>? baseBinds = null;
                foreach ((string profile, string step) in new[] { (ownProfile, "own grip"), (baseProfile, "base grip") })
                {
                    if (profile == baseProfile)
                        DeviceReferenceService.SetGrip(FssbDevice, F16Grip);
                    else
                        DeviceReferenceService.ClearChoice(FssbDevice);
                    AvaloniaRenderThread.Run(() =>
                    {
                        MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                        AvaloniaRenderThread.Wait(vm.RefreshDevicesCommand.ExecuteAsync(null));
                        AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                        AvaloniaRenderThread.Wait(vm.RefreshBindsCommand.ExecuteAsync(null));
                        AvaloniaRenderThread.Wait(vm.ShowDeviceReferenceForAsync(FssbDevice));
                        vm.SelectedCalloutPreview = "DCS · F-16C_50";
                        AvaloniaRenderThread.Wait(vm.ShowGripOfShownAircraftAsync());
                        Assert.True(F16Grip == vm.DeviceReference.Model!.Id, step + ": " + vm.DeviceReference.Model!.Id);
                        Dictionary<string, string> binds = vm.DeviceReferenceBindings(FssbDevice);
                        Assert.Contains("Fire gun", binds["JOY_BTN5"], StringComparison.Ordinal);
                        if (baseBinds == null)
                            baseBinds = binds;
                        else
                            Assert.Equal(baseBinds, binds);
                    });
                }
            }

            // Two aircraft on two grips (the F/A-18 grip has no published numbering): the same plan whether the F-16C's
            // grip is the base's or its own, the F/A-18C on its grip's known controls, never on a spare input.
            using (JsonDocument onBase = Plan("two-base", "F-16C_50>FA-18C_hornet", Fssb + "=" + F16Grip, Fssb + "@FA-18C_hornet=" + Fa18Grip))
            using (JsonDocument own = Plan("two-own", "F-16C_50>FA-18C_hornet", Fssb + "@F-16C_50=" + F16Grip, Fssb + "@FA-18C_hornet=" + Fa18Grip))
            {
                Assert.Equal(Assignments(onBase), Assignments(own));
                NoSpareInput(onBase);
                NoSpareInput(own);
                Dictionary<string, string> hornet = Assignments(own).Where(b => b.Key.EndsWith("[F/A-18C]", StringComparison.Ordinal))
                    .ToDictionary(b => b.Key, b => b.Value);
                Assert.Contains("|JOY_BTN2|", hornet["Fire gun [F/A-18C]"], StringComparison.Ordinal);       // its trigger second stage
                Assert.Contains("|JOY_BTN3|", hornet["Weapon release [F/A-18C]"], StringComparison.Ordinal);  // its red button
            }

            // Every grip state of the two aircraft with one grip flown: the grip only for the F-16C ("For the F-16C only",
            // the F/A-18C without an answer), only for the F/A-18C, for both, "Always this grip" - each plans exactly like the
            // grip on the base, with the priorities in tiers and side by side; an aircraft without an answer is said.
            foreach (string priorities in new[] { "F-16C_50>FA-18C_hornet", "F-16C_50|FA-18C_hornet" })
            {
                string tag = priorities.Contains('|') ? "bar" : "gt";
                using JsonDocument onBase = Plan("one-base-" + tag, priorities, Fssb + "=" + F16Grip);
                foreach ((string name, string[] grips, bool assumed) in new (string, string[], bool)[]
                         {
                             ("f16only", [Fssb + "@F-16C_50=" + F16Grip], true),
                             ("fa18only", [Fssb + "@FA-18C_hornet=" + F16Grip], true),
                             ("both", [Fssb + "@F-16C_50=" + F16Grip, Fssb + "@FA-18C_hornet=" + F16Grip], false),
                             ("always", [Fssb + "@*=" + F16Grip], false)
                         })
                {
                    using JsonDocument variant = Plan("one-" + name + "-" + tag, priorities, grips);
                    Assert.Equal(Assignments(onBase), Assignments(variant));
                    Assert.Equal(Modifiers(onBase), Modifiers(variant));
                    Assert.Equal(Quality(onBase), Quality(variant));
                    NoSpareInput(variant);
                    Dictionary<string, string> binds = Assignments(variant);
                    Assert.Contains("|JOY_BTN5|", binds["Fire gun"], StringComparison.Ordinal);
                    Assert.Contains("|JOY_BTN6|", binds["Weapon release"], StringComparison.Ordinal);
                    Assert.Contains("|JOY_BTN1|", binds["Trigger: first stage"], StringComparison.Ordinal);
                    List<string> said = variant.RootElement.GetProperty("Warnings").EnumerateArray().Select(w => w.GetString()!)
                        .Where(w => w.Contains("no grip was picked for it", StringComparison.Ordinal)).ToList();
                    Assert.True(assumed == (said.Count == 1), name + " " + tag + ": " + string.Join(" | ", said));
                    // (owner 2026-12-06: the F/A-18C flown with the F-16 grip - every function of its real stick by role on the
                    // F-16 grip, unshifted: trigger, pickle, sensor control and weapon select switches, trim, undesignate / NWS,
                    // A/P disengage paddle, RECCE; none on the throttle or a keypad, none not placed)
                    (List<string> misses, Dictionary<string, string> placed) = RealStickOnGrip(variant, engine, "fa-18c-lot-20", "FA-18C_hornet", Fssb);
                    Assert.True(misses.Count == 0, name + " " + tag + ": " + string.Join(" | ", misses));
                    Assert.True(placed.Count >= 15, name + " " + tag + ": " + string.Join(", ", placed.Select(p => p.Key + "=" + p.Value)));
                }
            }

            // The Warthog-style grip on the same base: the A-10C II's nose wheel steering on the grip's NWS button (the
            // tiller axis's labels never take a button's label).
            using (JsonDocument warthog = Plan("a10-grip", "A-10C II", Fssb + "=tianhang-a10c-grip"))
            {
                Dictionary<string, string> binds = Assignments(warthog);
                Assert.StartsWith(Fssb + " {", binds["Nosewheel steering"], StringComparison.Ordinal);
                Assert.Contains("|JOY_BTN4|", binds["Nosewheel steering"], StringComparison.Ordinal);
            }

            // Two grips, the F/A-18C first: the F-16C keeps its grip's controls, its essentials count the same.
            using (JsonDocument f16First = Plan("two-gt", "F-16C_50>FA-18C_hornet", Fssb + "@F-16C_50=" + F16Grip, Fssb + "@FA-18C_hornet=" + Fa18Grip))
            using (JsonDocument hornetFirst = Plan("two-rgt", "FA-18C_hornet>F-16C_50", Fssb + "@F-16C_50=" + F16Grip, Fssb + "@FA-18C_hornet=" + Fa18Grip))
            {
                NoSpareInput(hornetFirst);
                Dictionary<string, string> binds = Assignments(hornetFirst);
                Func<string, string> viper = name => binds.First(b => (b.Key == name || b.Key == name + " [F-16C]") && b.Value.Contains("F-16C_50", StringComparison.Ordinal)).Value;
                Assert.Contains("F-16C SSC {", viper("Fire gun"), StringComparison.Ordinal);
                Assert.Contains("|JOY_BTN5|", viper("Fire gun"), StringComparison.Ordinal);
                Assert.Contains("|JOY_BTN6|", viper("Weapon release"), StringComparison.Ordinal);
                Assert.Contains("|JOY_BTN1|", viper("Trigger: first stage"), StringComparison.Ordinal);
                // (its commands joining the input layers' relations of the other grip count as its essentials; the master
                // arm as an on / off pair or one toggle is the planner's choice of form)
                Assert.True(Math.Abs(EssentialTotal(f16First, "F-16C_50") - EssentialTotal(hornetFirst, "F-16C_50")) <= 1,
                    EssentialTotal(f16First, "F-16C_50") + " / " + EssentialTotal(hornetFirst, "F-16C_50"));
            }
        });
    }

    // Every stick function of an aircraft's real grip (cockpit database, next to the engine) that the plan has: on the given
    // device without a modifier - never on the throttle, a keypad, a layer, never "not placed". Returns the misses and
    // the function -> input of the ones placed.
    private static (List<string> Misses, Dictionary<string, string> Placed) RealStickOnGrip(JsonDocument plan, string engine, string variant, string aircraft, string device)
    {
        string cockpits = Path.Combine(Path.GetDirectoryName(engine)!, "DB", "Cockpits");
        List<string> functions = [];
        foreach (string file in Directory.GetFiles(cockpits, "*.json"))
        {
            using JsonDocument db = JsonDocument.Parse(File.ReadAllText(file));
            if (!db.RootElement.TryGetProperty("aircraft", out JsonElement planes))
                continue;
            foreach (JsonElement v in planes.EnumerateArray().Where(a => a.TryGetProperty("variants", out _)).SelectMany(a => a.GetProperty("variants").EnumerateArray()))
            {
                if (v.GetProperty("id").GetString() != variant || !v.TryGetProperty("controls", out JsonElement controls))
                    continue;
                foreach (JsonElement c in controls.EnumerateArray().Where(c => c.TryGetProperty("device", out JsonElement d) && d.GetString() == "stick" && c.TryGetProperty("functions", out _)))
                    functions.AddRange(c.GetProperty("functions").EnumerateArray().Select(f => f.TryGetProperty("fn", out JsonElement fn) ? fn.GetString() ?? string.Empty : string.Empty));
            }
        }
        functions = functions.Where(f => f.Length > 0 && f != "pitch" && f != "roll").Distinct(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(functions);
        Dictionary<string, List<JsonElement>> relations = new(StringComparer.Ordinal);
        foreach (JsonElement r in plan.RootElement.GetProperty("Relations").EnumerateArray().Where(r => !r.GetProperty("Removed").GetBoolean()))
        {
            foreach (JsonElement item in r.GetProperty("Items").EnumerateArray().Where(i => i.TryGetProperty("Plane", out JsonElement p) && p.GetString() == aircraft))
                (relations.TryGetValue(item.GetProperty("Function").GetString() ?? string.Empty, out List<JsonElement>? list) ? list : relations[item.GetProperty("Function").GetString() ?? string.Empty] = []).Add(r);
        }
        HashSet<string> notPlaced = plan.RootElement.TryGetProperty("NotPlaced", out JsonElement np)
            ? np.EnumerateArray().Where(m => m.TryGetProperty("Items", out _)).SelectMany(m => m.GetProperty("Items").EnumerateArray())
                .Where(i => i.TryGetProperty("Plane", out JsonElement p) && p.GetString() == aircraft).Select(i => i.GetProperty("Function").GetString() ?? string.Empty).ToHashSet(StringComparer.Ordinal)
            : [];
        List<string> misses = [];
        Dictionary<string, string> placed = new(StringComparer.Ordinal);
        foreach (string function in functions)
        {
            if (!relations.TryGetValue(function, out List<JsonElement>? on))
            {
                if (notPlaced.Contains(function))
                    misses.Add(function + ": not placed");
                continue;     // (no command of the aircraft in the game: the F/A-18C's radar unlock is its NWS button)
            }
            JsonElement? grip = on.Cast<JsonElement?>().FirstOrDefault(r => r!.Value.GetProperty("Device").GetString()!.StartsWith(device + " {", StringComparison.Ordinal) &&
                                                                         string.IsNullOrEmpty(r.Value.GetProperty("Modifier").GetString()));
            if (grip == null)
                misses.Add(function + ": " + string.Join(", ", on.Select(r => r.GetProperty("Device").GetString() + " " + r.GetProperty("Input").GetString() + " " + r.GetProperty("Modifier").GetString())));
            else
                placed[function] = grip.Value.GetProperty("Input").GetString()!;
        }
        return (misses, placed);
    }

    private static List<string> Quality(JsonDocument plan) =>
        plan.RootElement.GetProperty("Quality").EnumerateArray().Select(q => q.GetRawText()).ToList();   // (in order: the first priority first)

    private static int EssentialTotal(JsonDocument plan, string aircraft) =>
        plan.RootElement.GetProperty("Quality").EnumerateArray().Single(q => q.GetProperty("Aircraft").GetString() == aircraft).GetProperty("EssentialTotal").GetInt32();

    // The automatic expand (relations expand auto) plans an F-16C flown with its own grip on the curated Tianhang map:
    // new F-16C commands after a game update land on the grip's numbered controls, never on a spare input of the base,
    // and the profile comes out the same as with the grip on the base.
    [Fact]
    public void TesterPit_AutomaticExpand_UsesTheAircraftsOwnGripMap()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips-autoexpand", "report277-rogue.tsv", (root, _) =>
        {
            const string Fssb = "F-16C SSC";
            const string F16Grip = "tianhang-f16-grip";
            // The game lists as reading the controls writes them, and a fake DCS install with the F-16C.
            string lists = Path.Combine(root, "data", "GameData", "DB", "DCS");
            Directory.CreateDirectory(lists);
            foreach (string file in Directory.GetFiles(Path.Combine(Path.GetDirectoryName(engine)!, "DB", "DCS")))
                File.Copy(file, Path.Combine(lists, Path.GetFileName(file)));
            string install = Path.Combine(root, "DCS World");
            Directory.CreateDirectory(Path.Combine(install, "bin"));
            File.WriteAllText(Path.Combine(install, "bin", "DCS.exe"), string.Empty);
            AutoExpandRealEngineTests.Module(install, "F-16C", "F-16C_50", "F-16C Viper");
            Run(engine, ["games", "install", "set", "DCS", install]);

            Dictionary<string, string> inputsOfGrip = new(StringComparer.OrdinalIgnoreCase);
            List<(string Profile, string Known, string[] Grip)> pits = [];
            // (every grip state that flies the F-16C with the Tianhang grip: its own answer, the base's, "Always", and only the
            // F/A-18C's - the F-16C without an answer then flies the one grip known on the base)
            foreach ((string name, string grip) in new[] { ("own", Fssb + "@F-16C_50=" + F16Grip), ("base", Fssb + "=" + F16Grip), ("always", Fssb + "@*=" + F16Grip),
                         ("hornet-only", Fssb + "@FA-18C_hornet=" + F16Grip) })
            {
                string profile = Path.Combine(root, name + ".pr0file");
                string plan = Path.Combine(root, name + "-plan.json");
                Run(engine, ["profile", "new", profile]);
                Run(engine, ["--profile", profile, "setup", "plan", "--games", "DCS", "--priorities", "F-16C_50", "--only-aircraft", "F-16C_50", "--modifiers", "1",
                    "--head-tracking", "yes", "--grip", grip, "--out-plan", plan]);
                Run(engine, ["--profile", profile, "setup", "apply", "--plan", plan]);
                if (name == "own")
                {
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(plan));
                    JsonElement own = Assert.Single(doc.RootElement.GetProperty("AircraftGrips").EnumerateArray());
                    Assert.Equal(F16Grip, own.GetProperty("Grip").GetString());
                    foreach (JsonElement input in own.GetProperty("Inputs").EnumerateArray())
                        inputsOfGrip[input.GetProperty("Input").GetString()!] = input.GetProperty("Control").GetString() ?? string.Empty;
                }
                string known = Path.Combine(root, name + "-known.json");
                // (the profile keeps the F-16C's own grip; the base's grip comes on the command line, as the app passes it)
                string[] gripArgs = name == "own" ? [] : ["--grip", grip];
                Run(engine, ["--profile", profile, "relations", "expand", "auto", "--baseline", "--known", known]);
                pits.Add((profile, known, gripArgs));
            }
            Assert.NotEmpty(inputsOfGrip);

            // The update: twelve new F-16C commands.
            AutoExpandRealEngineTests.AddCommands(Path.Combine(lists, "F-16C_50.html"), Path.Combine(lists, "FA-18C_hornet.html"));
            List<string> outcomes = [];
            List<Dictionary<string, string>> binds = [];
            foreach ((string profile, string known, string[] gripArgs) in pits)
            {
                using (JsonDocument result = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(
                           Run(engine, ["--profile", profile, "relations", "expand", "auto", "--known", known, "--llm", "off", .. gripArgs]))))
                {
                    JsonElement viper = Assert.Single(result.RootElement.GetProperty("Targets").EnumerateArray(), t => t.GetProperty("Target").GetString() == "DCS|F-16C_50");
                    Assert.True(viper.GetProperty("NewCommands").GetInt32() >= 12, viper.GetRawText());
                    outcomes.Add(viper.GetProperty("Applied").GetRawText() + viper.GetProperty("Open").GetRawText());
                }
                Dictionary<string, string> pit = [];
                using (JsonDocument relations = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(Run(engine, ["--profile", profile, "binds", "list"]))))
                {
                    foreach (JsonElement bind in relations.RootElement.GetProperty("Binds").EnumerateArray())
                        pit[bind.GetProperty("RelationName").GetString()!] = bind.GetRawText();
                }
                binds.Add(pit);
            }
            for (int i = 1; i < pits.Count; i++)
            {
                Assert.Equal(outcomes[0], outcomes[i]);
                Assert.Equal(binds[0], binds[i]);
            }
            // Every bind on the FSSB is on a control of the curated Tianhang map, none on a spare input.
            foreach (KeyValuePair<string, string> bind in binds[0])
            {
                using JsonDocument doc = JsonDocument.Parse(bind.Value);
                string device = doc.RootElement.GetProperty("Joystick").GetString() ?? string.Empty;
                string input = (doc.RootElement.GetProperty("JButton").GetString() is { Length: > 0 } button ? button : doc.RootElement.GetProperty("JAxis").GetString()) ?? string.Empty;
                if (!device.StartsWith(Fssb, StringComparison.Ordinal) || input.Length == 0)
                    continue;
                Assert.True(inputsOfGrip.TryGetValue(input, out string? control), bind.Key + " on " + input + ": not on the grip");
                Assert.DoesNotContain(".base.button.in", control!, StringComparison.Ordinal);
            }
        });
    }

    // The plan's relations: name -> device|input|modifier|aircraft.
    private static Dictionary<string, string> Assignments(JsonDocument plan) =>
        plan.RootElement.GetProperty("Relations").EnumerateArray().Where(r => !r.GetProperty("Removed").GetBoolean())
            .ToDictionary(r => r.GetProperty("Name").GetString()!, r => r.GetProperty("Device").GetString() + "|" + r.GetProperty("Input").GetString() + "|" +
                r.GetProperty("Modifier").GetString() + "|" + string.Join(",", r.GetProperty("Aircraft").EnumerateArray().Select(a => a.GetString()).OrderBy(a => a, StringComparer.OrdinalIgnoreCase)));

    private static List<string> Modifiers(JsonDocument plan) =>
        plan.RootElement.GetProperty("Modifiers").EnumerateArray().Select(m => m.GetProperty("Name").GetString() + "|" + m.GetProperty("Device").GetString() + "|" + m.GetProperty("Input").GetString())
            .OrderBy(m => m, StringComparer.Ordinal).ToList();

    // Every bind on a device is on an input of the model its aircraft fly with (the aircraft's own grip, else the plan's
    // devices); no input the model leaves out (spare) and no generic "base button" the catalog does not know.
    private static void NoSpareInput(JsonDocument plan)
    {
        JsonElement rootElement = plan.RootElement;
        Dictionary<string, string> common = rootElement.GetProperty("Inputs").EnumerateArray()
            .ToDictionary(i => i.GetProperty("Device").GetString() + "|" + i.GetProperty("Input").GetString(), i => i.GetProperty("Control").GetString() ?? string.Empty);
        List<(HashSet<string> Aircraft, Dictionary<string, string> Inputs)> own = [];
        if (rootElement.TryGetProperty("AircraftGrips", out JsonElement grips))
        {
            foreach (JsonElement grip in grips.EnumerateArray())
            {
                own.Add((grip.GetProperty("Aircraft").EnumerateArray().Select(a => a.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase),
                    grip.GetProperty("Inputs").EnumerateArray().ToDictionary(i => grip.GetProperty("Device").GetString() + "|" + i.GetProperty("Input").GetString(),
                        i => i.GetProperty("Control").GetString() ?? string.Empty)));
            }
        }
        foreach (JsonElement relation in rootElement.GetProperty("Relations").EnumerateArray().Where(r => !r.GetProperty("Removed").GetBoolean() && r.GetProperty("Device").GetString()!.StartsWith("F-16C SSC", StringComparison.Ordinal)))
        {
            string key = relation.GetProperty("Device").GetString() + "|" + relation.GetProperty("Input").GetString();
            List<string> aircraft = relation.GetProperty("Aircraft").EnumerateArray().Select(a => a.GetString()!).ToList();
            foreach (string plane in aircraft)
            {
                Dictionary<string, string> model = own.FirstOrDefault(o => o.Aircraft.Contains(plane)).Inputs ?? common;
                Assert.True(model.TryGetValue(key, out string? control), relation.GetProperty("Name").GetString() + " (" + plane + ") on " + key + ": no input of the grip");
                Assert.DoesNotContain(".base.button.in", control!, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void ExpandMapsByRoleToTheOtherGrip_AndLeavesTheF16Alone()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips-expand", "grips-rogue-tm.tsv", (root, render) =>
        {
            string profile = Path.Combine(root, "Viper pilot.pr0file");
            string plan = Path.Combine(root, "plan.json");
            Run(engine, ["profile", "new", profile]);
            Run(engine, ["--profile", profile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50", "--priorities", "F-16C_50", "--grip", Base + "=" + Viper, "--out-plan", plan]);
            Run(engine, ["--profile", profile, "setup", "apply", "--plan", plan]);
            Dictionary<string, string> bindsBefore = Binds(engine, profile);
            DeviceReferenceService.SetGrip(Base, Viper);

            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.LoadDeviceCardsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.OpenExpandRelationsCommand.ExecuteAsync(null));
                vm.ExpandTargetTree.Find("FA-18C_hornet")!.IsChecked = true;
                // The base does not swap grips (the default): no grip question, no grip per aircraft in the plan.
                Assert.Empty(vm.ExpandGripQuestions);
                vm.ExpandTargetTree.Find("FA-18C_hornet")!.IsChecked = false;
                Assert.True(AvaloniaRenderThread.Wait(vm.SetGripSwapAsync(Base, true)), vm.StatusText);
                vm.ExpandTargetTree.Find("FA-18C_hornet")!.IsChecked = true;
                // "Which grip do you fly the F/A-18C with?": the base's grip preselected.
                Assert.True(vm.ExpandGripQuestions.Count == 1, "connected: " + string.Join("; ", vm.ConnectedDevices) + " | grip: " + DeviceReferenceService.GripOf(Base) +
                    " | grips of it: " + string.Join(",", DeviceReferenceService.Catalog.GripsOf(DeviceReferenceService.Catalog.Find(Viper)?.Base ?? "").Select(g => g.Id)) +
                    " | targets: " + string.Join(",", vm.ExpandTargetTokens()));
                ExpandGripQuestion question = vm.ExpandGripQuestions[0];
                Assert.Equal(Base, question.Device);
                Assert.Equal(Viper, question.SelectedGrip!.Id);
                question.SelectedGrip = question.Grips.Single(g => g.Id == Hornet);
                if (!string.IsNullOrWhiteSpace(render))
                    RenderExpand(vm, render, "expand-question");

                AvaloniaRenderThread.Wait(vm.MakeExpandPlanCommand.ExecuteAsync(null));
                Assert.True(vm.HasExpandPlan, vm.ExpandStatus);
                List<ExpandLineItem> lines = vm.ExpandCategories.SelectMany(c => c.Lines).ToList();
                // By role: the F-16C's sensor select (DMS) moves to the Hornet grip's sensor control hat, said why.
                Assert.Contains(lines, l => l.IsNew && l.Why.Contains("moved for the", StringComparison.Ordinal));
                Assert.Contains(lines, l => l.IsNew && l.InputText.Contains("SENSOR CONTROL", StringComparison.OrdinalIgnoreCase));
                // What the Hornet grip has no control for is not placed, with the reason.
                Assert.Contains(lines, l => l.IsUnplaced && l.Why.Contains("has no", StringComparison.Ordinal));
                if (!string.IsNullOrWhiteSpace(render))
                    RenderExpand(vm, render, "expand-plan");
                Assert.True(AvaloniaRenderThread.Wait(vm.ApplyExpandPlanAsync()), vm.ExpandStatus);
                Assert.Contains(vm.AircraftGrips, e => e.Aircraft == "FA-18C_hornet" && e.Grip == Hornet);
            });
            // Never another aircraft's binds: every bind the profile had is the same (the F/A-18C got new relations).
            Dictionary<string, string> bindsAfter = Binds(engine, profile);
            Assert.All(bindsBefore, b => Assert.Equal(b.Value, bindsAfter.GetValueOrDefault(b.Key)));
            Assert.True(bindsAfter.Count > bindsBefore.Count);
        });
    }

    [Fact]
    public void DevicesOnlyInTheBinds_AreGrouped_RemovedAtOnce_AndUndoRestoresTheProfile()
    {
        string? engine = DuplicateFixture.EnginePath();
        if (engine == null)
            return;
        RunInSandbox(engine, "grips-devices", "grips-rogue-tm.tsv", (root, render) =>
        {
            string profile = Path.Combine(root, "Pit.pr0file");
            string plan = Path.Combine(root, "plan.json");
            Run(engine, ["profile", "new", profile]);
            Run(engine, ["--profile", profile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50,FA-18C_hornet", "--priorities", "F-16C_50|FA-18C_hornet",
                "--grip", Base + "=" + Viper, "--out-plan", plan]);
            Run(engine, ["--profile", profile, "setup", "apply", "--plan", plan]);
            // The panels are unplugged now: their binds stay in the profile.
            Environment.SetEnvironmentVariable("JOYPRO_FAKE_DEVICES", Fixture(engine, "grips-rogue-tm-unplugged.tsv"));

            AvaloniaRenderThread.Run(() =>
            {
                MainWindowViewModel vm = new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine, ProfilePath = profile };
                AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.RefreshBindsCommand.ExecuteAsync(null));
                AvaloniaRenderThread.Wait(vm.LoadDeviceCardsCommand.ExecuteAsync(null));
                Assert.All(vm.ConnectedDeviceCards, c => Assert.True(c.Connected));
                Assert.Contains(vm.ConnectedDeviceCards, c => c.Device == Base);
                Assert.NotEmpty(vm.OldDeviceCards);
                Assert.All(vm.OldDeviceCards, c => Assert.False(c.Connected));
                // Where each comes from: "From your DCS binds", with the count of its binds.
                Assert.All(vm.OldDeviceCards, c => Assert.Equal("From your DCS World binds", c.SourceText));
                Assert.All(vm.OldDeviceCards, c => Assert.True(c.BindCount > 0, c.Title));
                Assert.Contains(vm.OldDeviceCards.Count.ToString(), vm.OldDevicesHeader, StringComparison.Ordinal);
                Assert.Contains(vm.OldDeviceCards.Count.ToString(), vm.OldDevicesStartText, StringComparison.Ordinal);
                Assert.False(vm.OldDevicesExpanded);

                // The Start page's line opens Settings > Devices with the group open.
                vm.ShowOldDevicesCommand.Execute(null);
                Assert.True(vm.OldDevicesExpanded);
                vm.OpenRemoveOldDevicesCommand.Execute(null);
                Assert.True(vm.RemoveOldDevicesOpen);
                Assert.Equal(vm.OldDeviceCards.Count, vm.OldDeviceChoices.Count);
                Assert.All(vm.OldDeviceChoices, c => Assert.True(c.IsChecked));
                if (!string.IsNullOrWhiteSpace(render))
                {
                    RenderMain(vm, render, "devices-remove", UiStage.Settings, main => ScrollTo(main, c => c.Name == "OldDevicesGroup"));
                    vm.CurrentStage = UiStage.Start;
                    string line = vm.OldDevicesStartText;
                    RenderMain(vm, render, "start-devices", UiStage.Start, main => ScrollTo(main, c => c is Avalonia.Controls.Button { Content: string text } && text == line, bottom: true));
                    vm.ShowOldDevicesCommand.Execute(null);
                }

                byte[] before = File.ReadAllBytes(profile);
                int old = vm.OldDeviceCards.Count;
                AvaloniaRenderThread.Wait(vm.RemoveOldDevicesCommand.ExecuteAsync(null));
                Assert.Empty(vm.OldDeviceCards);
                Assert.NotEqual(before, File.ReadAllBytes(profile));
                Assert.Contains(old.ToString(), vm.StatusText, StringComparison.Ordinal);
                // Undo: the profile as it was, byte for byte.
                AvaloniaRenderThread.Wait(vm.UndoLastChangeCommand.ExecuteAsync(null));
                Assert.Equal(before, File.ReadAllBytes(profile));
            });
        });
    }

    // ------------------------------------------------------------------ helpers

    private static string Fixture(string engine, string name) =>
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(engine)!)!)!)!, "tests", "fixtures", "setupwizard", name);

    // The test's own data folder, fake devices and grips file; everything is put back afterwards.
    private static void RunInSandbox(string engine, string name, string devices, Action<string, string?> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", name + "-" + Guid.NewGuid().ToString("N"));
        string? render = Environment.GetEnvironmentVariable("JOYPRO_GRIPS_RENDER_OUT");
        Dictionary<string, string?> previous = new();
        Dictionary<string, string> environment = new(DuplicateFixture.Environment(root))
        {
            ["JOYPRO_FAKE_DEVICES"] = Fixture(engine, devices),
            ["JOYPRO_INSTALL_DETECTION"] = "off",
            ["JOYPRO_DEVICE_KB"] = string.Empty
        };
        Func<string?> catalog = DeviceReferenceService.CatalogFolderOverride;
        try
        {
            Assert.True(File.Exists(environment["JOYPRO_FAKE_DEVICES"]), environment["JOYPRO_FAKE_DEVICES"]);
            foreach (KeyValuePair<string, string> variable in environment)
            {
                previous[variable.Key] = Environment.GetEnvironmentVariable(variable.Key);
                Environment.SetEnvironmentVariable(variable.Key, variable.Value.Length == 0 ? null : variable.Value);
            }
            Directory.CreateDirectory(root);
            DeviceReferenceService.CatalogFolderOverride = () => DeviceReferenceTests.ShippedCatalog;
            DeviceReferenceService.Reload();
            test(root, string.IsNullOrWhiteSpace(render) ? null : render);
        }
        finally
        {
            foreach (KeyValuePair<string, string?> variable in previous)
                Environment.SetEnvironmentVariable(variable.Key, variable.Value);
            DeviceReferenceService.CatalogFolderOverride = catalog;
            DeviceReferenceService.Reload();
            EngineServerPool.StopAll();
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
            catch (Exception)
            {
            }
        }
    }

    private static string Run(string engine, List<string> args)
    {
        List<string> all = ["--status", "false", "--benchmark", "false", "--load-corrections", "false", .. args];
        EngineCommandResult result = new EngineCliClient().RunProcessAsync(engine, all, new EngineRunOptions(), CancellationToken.None).GetAwaiter().GetResult();
        Assert.True(result.ExitCode == 0, string.Join(" ", args) + ": " + result.StandardError + result.StandardOutput);
        return result.StandardOutput;
    }

    // engine devices grips list on the render thread (Run blocks it: the engine call needs the dispatcher pumped).
    private static string GripsOnUi(string engine, string profile)
    {
        List<string> all = ["--status", "false", "--benchmark", "false", "--load-corrections", "false", "--profile", profile, "devices", "grips", "list"];
        EngineCommandResult result = AvaloniaRenderThread.Wait(new EngineCliClient().RunProcessAsync(engine, all, new EngineRunOptions(), CancellationToken.None));
        Assert.True(result.ExitCode == 0, result.StandardError + result.StandardOutput);
        return result.StandardOutput;
    }

    // Where is what (engine setup preview from the profile): the model the stick base is drawn as for an aircraft.
    private static string PreviewModel(string engine, string profile, string root, string aircraft)
    {
        string output = Run(engine, ["--profile", profile, "setup", "preview", "--from-profile", "--game", "DCS", "--aircraft", aircraft, "--grip", Base + "=" + Viper,
            "--out-dir", Path.Combine(root, "preview-" + aircraft), "--live-data"]);
        using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(output));
        return doc.RootElement.GetProperty("Devices").EnumerateArray().Where(d => d.GetProperty("Device").GetString() == Base)
            .Select(d => d.GetProperty("Model").GetString() ?? string.Empty).Single();
    }

    // The profile's binds by relation (engine binds list): the whole bind as JSON.
    private static Dictionary<string, string> Binds(string engine, string profile)
    {
        using JsonDocument doc = JsonDocument.Parse(MainWindowViewModel.ExtractJsonPayload(Run(engine, ["--profile", profile, "binds", "list"])));
        return doc.RootElement.GetProperty("Binds").EnumerateArray().ToDictionary(b => b.GetProperty("RelationName").GetString()!, b => b.GetRawText(), StringComparer.OrdinalIgnoreCase);
    }

    // The main window at 1280x800 and 1920x1080, Light and Dark.
    private static void RenderMain(MainWindowViewModel vm, string folder, string step, UiStage stage, Action<MainWindow>? prepare = null)
    {
        Directory.CreateDirectory(folder);
        vm.CurrentStage = stage;
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach ((int width, int height) in new[] { (1280, 800), (1920, 1080) })
                UiDesignRenderTests.RenderWindow(vm, width, height, Path.Combine(folder, step + "-" + width + "-" + theme + ".png"), prepare);
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    // The page scrolled so the control is in view (at the top, or in the middle of the page).
    private static void ScrollTo(MainWindow main, Func<Avalonia.Controls.Control, bool> which, bool bottom = false)
    {
        Avalonia.Controls.Control? target = main.GetVisualDescendants().OfType<Avalonia.Controls.Control>().FirstOrDefault(c => which(c) && c.IsEffectivelyVisible);
        Assert.NotNull(target);
        Avalonia.Controls.ScrollViewer? outer = target.GetVisualAncestors().OfType<Avalonia.Controls.ScrollViewer>().FirstOrDefault(v => v.Extent.Height > v.Viewport.Height + 1);
        if (outer is not { Content: Avalonia.Visual content } scroll ||
            target.TranslatePoint(new Point(0, 0), content) is not { } at)
            return;
        double y = bottom ? at.Y - scroll.Viewport.Height / 2 : at.Y - 8;
        scroll.Offset = new Vector(scroll.Offset.X, Math.Clamp(y, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
    }

    // The Setup wizard's Priorities step with the grip card in view.
    private static void RenderWizard(SetupWizardViewModel vm, string folder, string step, string target = "AircraftGripCard", bool visible = true)
    {
        Directory.CreateDirectory(folder);
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach ((int width, int height) in new[] { (1280, 800), (1920, 1080) })
            {
                using HiddenWindow page = HiddenWindow.Create(new SetupWizardWindow { DataContext = vm, RequestedThemeVariant = variant }, new Size(width, height));
                page.Settle();
                Avalonia.Controls.Control card = page.Page.GetVisualDescendants().OfType<Avalonia.Controls.Control>()
                    .Where(c => c.Name == target).OrderByDescending(c => c.IsEffectivelyVisible).First();
                Assert.Equal(visible, card.IsEffectivelyVisible);
                // (scrolled so the card is in view; above it the priority list)
                if (visible && card.GetVisualAncestors().OfType<Avalonia.Controls.ScrollViewer>().FirstOrDefault() is { } scroll && scroll.Content is Avalonia.Visual content &&
                    card.TranslatePoint(new Point(0, 0), content) is { } at)
                    scroll.Offset = new Vector(0, Math.Max(0, at.Y + card.Bounds.Height - scroll.Viewport.Height + 16));
                page.Settle();
                GateRender.Save(page, width, height, 1, Path.Combine(folder, step + "-" + width + "-" + theme + ".png"));
            }
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    // The Layout page with the switch "I swap grips on this base between aircraft" in view.
    private static void RenderLayoutSwap(MainWindowViewModel vm, string folder, string step)
    {
        // (the Layout page shown picks a device of its own: the base again, with the F/A-18C shown)
        vm.CurrentStage = UiStage.Layout;
        AvaloniaRenderThread.Wait(vm.ShowDeviceReferenceForAsync(Base));
        vm.SelectedCalloutPreview = "DCS · FA-18C_hornet";
        AvaloniaRenderThread.Wait(vm.ShowGripOfShownAircraftAsync());
        Assert.True(vm.ShowLayoutGripSwap);
        RenderMain(vm, folder, step, UiStage.Layout);
    }

    private static void RenderExpand(MainWindowViewModel vm, string folder, string step)
    {
        Directory.CreateDirectory(folder);
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach ((int width, int height) in new[] { (1280, 800), (1920, 1080) })
            {
                using HiddenWindow page = HiddenWindow.Create(new ExpandRelationsWindow { DataContext = vm }, new Size(width, height));
                page.Settle();
                GateRender.Save(page, width, height, 1, Path.Combine(folder, step + "-" + width + "-" + theme + ".png"));
            }
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }
}
