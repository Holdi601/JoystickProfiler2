using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views.Controls;
using Xunit;

namespace JoyPro.Gui.Tests;

// GitHub #16 and the owner's rule (docs/ui-close-vs-delete.md): the x only closes or cancels; everything that deletes,
// removes, clears or unbinds data shows the bin and asks every time (ConfirmDeleteAsync, no "Do not ask again").
// Declining keeps the data: the engine gets no change.
[SupportedOSPlatform("windows")]
public sealed class CloseVsDeleteTests
{
    // An x on these is fine: they clear a search, a context chip or a filter / sort chip, or close the profile (the file
    // stays). None of them deletes data.
    private static readonly HashSet<string> CloseNotData = new(StringComparer.Ordinal)
    {
        "ClearSettingsSearchCommand", "ClearAssistantContextCommand", "ClearWorkspaceCommand",
        "RemoveBuilderSearchPlaneCommand", "RemoveCommand", "Remove"
    };

    private static readonly Regex DataWords = new("Remove|Delete|Clear|Unbind|Detach|Forget|Free", RegexOptions.Compiled);

    [Fact]
    public void NoCloseGlyph_OnARemoveDeleteClearOrUnbindCommand()
    {
        List<string> wrong = [];
        int closeButtons = 0;
        foreach (string file in AxamlFiles())
        {
            string text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"<(Button|MenuItem|ToggleButton|SplitButton)\b([^>]*?)(/?)>", RegexOptions.Singleline))
            {
                string attributes = m.Groups[2].Value;
                string inner = string.Empty;
                if (m.Groups[3].Value != "/")
                {
                    int end = text.IndexOf("</" + m.Groups[1].Value + ">", m.Index, StringComparison.Ordinal);
                    inner = end > m.Index ? text[(m.Index + m.Length)..end] : string.Empty;
                }
                bool closeGlyph = attributes.Contains("Icon.Close", StringComparison.Ordinal) || inner.Contains("Icon.Close", StringComparison.Ordinal) ||
                                  Regex.IsMatch(attributes, "Content=\"[×✕✖xX]\"");
                if (!closeGlyph)
                    continue;
                closeButtons++;
                Match command = Regex.Match(attributes, "Command=\"\\{Binding ([^}]*?)\\}\"");
                string name = command.Success ? command.Groups[1].Value.Split('.').Last().Split(',')[0].Trim() : string.Empty;
                if (name.Length > 0 && DataWords.IsMatch(name) && !CloseNotData.Contains(name))
                    wrong.Add(Path.GetFileName(file) + ":" + (text[..m.Index].Count(c => c == '\n') + 1) + " " + name);
            }
        }
        Assert.True(closeButtons > 10, "the scan found the close buttons");
        Assert.True(wrong.Count == 0, "An x on a command that removes data (use the bin and ask): " + string.Join(", ", wrong));
    }

    [Fact]
    public void NoXGlyph_DrawnAsADeleteMark()
    {
        // The vJoy graph drew "×" on a node (removes the function) and on a wire (takes it out): a bin now.
        foreach (string file in Directory.GetFiles(GuiFolder(), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
        {
            string text = File.ReadAllText(file);
            Assert.False(Regex.IsMatch(text, "Text\\([^;]*\"[×✕✖]\""), Path.GetFileName(file) + " draws an x glyph");
        }
    }

    [Fact]
    public void NoText_TellsToRemoveWithAnX()
    {
        // The vJoy graph's hint said "Click a wire, then its × ... × on a function removes it" after the marks became bins
        // (2.7.11): no shown text (axaml, code, F1 help) may name an x glyph as the way to remove, delete or disconnect.
        Regex removing = new("remov|delet|disconnect|unbind|clear|takes? (it|them) out", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        List<string> wrong = [];
        IEnumerable<string> files = AxamlFiles()
            .Concat(Directory.GetFiles(GuiFolder(), "*.cs", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles(Path.Combine(GuiFolder(), "Resources"), "*.json", SearchOption.AllDirectories))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) &&
                        !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));
        foreach (string file in files)
        {
            string text = File.ReadAllText(file);
            // The texts: '...' in an axaml markup extension (and "..." attributes), "..." in code and JSON.
            string pattern = file.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase) ? @"'(?:[^'\\]|\\.)*'|""[^""]*""" : @"""(?:[^""\\]|\\.)*""";
            foreach (Match m in Regex.Matches(text, pattern))
            {
                if (Regex.IsMatch(m.Value, "[×✕✖]") && removing.IsMatch(m.Value))
                    wrong.Add(Path.GetFileName(file) + ":" + (text[..m.Index].Count(c => c == '\n') + 1));
            }
        }
        Assert.True(wrong.Count == 0, "A text names an x as the way to remove (it is the bin; the x only closes): " + string.Join(", ", wrong));
    }

    // Buttons and menu items whose command (or Remove/Delete/Unbind/Clear word) touches no saved data: a filter, search,
    // selection or tick, a stepper, an unsaved draft, an "ask again" reset or a size back to 100 %
    // (docs/ui-close-vs-delete.md "Not asked"). Everything else that removes shows the bin.
    private static readonly HashSet<string> RemovesNoData = new(StringComparer.Ordinal)
    {
        // filters, searches, chips, sort levels
        "ClearFiltersCommand", "ClearCompareCommand", "RemoveBuilderSearchPlaneCommand", "ClearBuilderGameFilterCommand", "ClearAssistantContextCommand",
        "ClearSettingsSearchCommand", "ClearGroupsCommand", "ClearDevicesCommand", "ClearGamesCommand", "ClearAllCommand", "Remove", "RemoveCommand", "ResetCommand",
        // selections and ticks
        "ClearGroupRemoveSelectionCommand", "ClearRelationNodeSelectionCommand", "ClearModifierSelectionCommand", "ClearBuilderChecksCommand",
        "ClearCatalogChecksCommand", "ClearMissingReviewTicksCommand", "ClearDcsFfbDeviceSelectionCommand", "ClearRelationSelectionClicked",
        "ClearLayoutEditorConnectorSourcePointCommand",
        // steppers and unsaved drafts (the editor's Save keeps them)
        "CalloutRemoveRowCommand", "RemoveBandCommand", "RemoveCountCommand", "ClearCommand", "ResetCurveLinearCommand", "ResetNodeAircraftCommand",
        "DiscardAiPlanCommand", "DiscardLayoutCommand", "ResetHudStyleCommand", "ResetEditingThemeCommand", "RemoveAutoAssignAddedDeviceCommand",
        "ClearBuilderFunctionCommand",
        // "ask again", sizes, undo, cancel, close (the file stays), detect the game folder again
        "ResetToursCommand", "ClearSkippedUpdateCommand", "ForgetPhotoAnswersCommand", "ResetTextScaleCommand", "ResetUiScaleCommand",
        "UndoLayoutResetCommand", "RemoveViewChangeCommand", "CancelRemoveOldDevicesCommand", "ClearWorkspaceCommand", "ClearGameInstallFolderCommand",
        // force feedback: no pause button (pick one again), effects back to the recommendation (all of them asks first)
        "ClearFfbPauseButtonCommand", "ResetFfbEffectCommand", "ResetFfbEffectsCommand"
    };

    [Fact]
    public void EveryRemovingButton_ShowsTheBin()
    {
        // 2.7.11: the FFB telemetry export's Remove (CommandParameter="remove") was a plain text button without a question.
        Regex removingCommand = new("Remove|Delete|Clear|Unbind|Detach|Forget|Free|Reset|Wipe|Discard|Uninstall", RegexOptions.Compiled);
        Regex removingWord = new(@"^\{l:T '(Remove|Delete|Unbind|Clear|Uninstall)\b", RegexOptions.Compiled);
        List<string> wrong = [];
        int bins = 0;
        foreach (string file in AxamlFiles())
        {
            string text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"<(Button|MenuItem|SplitButton)\b([^>]*?)(/?)>", RegexOptions.Singleline))
            {
                string attributes = m.Groups[2].Value;
                string inner = string.Empty;
                if (m.Groups[3].Value != "/")
                {
                    int end = text.IndexOf("</" + m.Groups[1].Value + ">", m.Index, StringComparison.Ordinal);
                    inner = end > m.Index ? text[(m.Index + m.Length)..end] : string.Empty;
                }
                Match command = Regex.Match(attributes, "Command=\"\\{Binding ([^}]*?)\\}\"");
                Match click = Regex.Match(attributes, "Click=\"(\\w+)\"");
                string name = command.Success ? command.Groups[1].Value.Split('.').Last().Split(',')[0].Trim() : click.Success ? click.Groups[1].Value : string.Empty;
                if (name.Length == 0)
                    continue; // a sample (the theme preview) does nothing
                Match parameter = Regex.Match(attributes, "CommandParameter=\"([^\"]*)\"");
                Match label = Regex.Match(attributes, "(?:Content|Header)=\"([^\"]*)\"");
                bool removes = removingCommand.IsMatch(name) ||
                               (parameter.Success && Regex.IsMatch(parameter.Groups[1].Value, "^(remove|delete|uninstall|clear)$", RegexOptions.IgnoreCase)) ||
                               (label.Success && removingWord.IsMatch(label.Groups[1].Value));
                if (!removes || RemovesNoData.Contains(name))
                    continue;
                if (attributes.Contains("Icon.Delete", StringComparison.Ordinal) || inner.Contains("Icon.Delete", StringComparison.Ordinal))
                    bins++;
                else
                    wrong.Add(Path.GetFileName(file) + ":" + (text[..m.Index].Count(c => c == '\n') + 1) + " " + name);
            }
        }
        Assert.True(bins > 30, "the scan found the bins: " + bins);
        Assert.True(wrong.Count == 0, "A button that removes data without the bin (Icon.Delete + ConfirmDeleteAsync, or list it above when no data goes): " + string.Join(", ", wrong));
    }

    [Fact]
    public void VJoyGraph_BinsSayRemove_AskWithTheBin_DecliningKeeps()
    {
        // The vJoy function graph: the bin of a node and of a selected wire say "Remove ..." (tooltip) and ask; no answer
        // means the engine is not asked.
        string folder = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "cvd-" + Guid.NewGuid().ToString("N"));
        try
        {
            AvaloniaRenderThread.Run(() =>
            {
                (MainWindowViewModel vm, VfFakeEngine engine, _) = AvaloniaRenderThread.Wait(VirtualFunctionsGuiTests.CreateVmAsync(folder, VirtualFunctionGraphModesGuiTests.EngineWithChain()));
                Assert.True(AvaloniaRenderThread.Wait(vm.ConnectVirtualFunctionsAsync("f1", "band2", "f2", "in")));
                List<ConfirmRequest> asked = Decline(vm);
                VirtualFunctionGraphView graph = new() { Host = vm, Functions = vm.VirtualFunctionGraph };

                VfGraphNode curve = graph.Nodes.Single(n => n.Function.Id == "f3");
                Assert.StartsWith("Remove the function", graph.TipAt(curve.RemoveMark.Center));
                Assert.Equal(string.Empty, graph.TipAt(new Point(curve.Bounds.X + 40, curve.Bounds.Bottom - 4)));
                graph.PressAt(curve.RemoveMark.Center, 1);
                Assert.StartsWith("Remove", AssertDeleteQuestion(asked, "Rudder curve").Title);
                Assert.DoesNotContain(engine.Calls, c => VirtualJoystickTests.Seq(c, "vjoy", "functions", "remove"));

                VfGraphNode latch = graph.Nodes.Single(n => n.Function.Id == "f2");
                graph.PressAt(latch.Inputs.Single().Anchor, 1);
                Assert.NotNull(graph.SelectedWire);
                Point mid = VfGraphLayout.WirePoint(graph.SelectedWire!.From.Anchor, graph.SelectedWire.To.Anchor, 0.5);
                Assert.StartsWith("Remove the wire", graph.TipAt(mid));
                graph.PressAt(mid, 1);
                AssertDeleteQuestion(asked, "wire");
                Assert.DoesNotContain(engine.Calls, c => VirtualJoystickTests.Seq(c, "vjoy", "functions", "set", "--game", "DCS", "--id", "f2", "--input", "in="));
                Assert.Equal(3, vm.VirtualFunctionGraph.Count);
            });
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    [Fact]
    public void ConfirmationSettings_HaveNoSwitchForDeleting()
    {
        string panel = File.ReadAllText(Path.Combine(GuiFolder(), "Views", "Controls", "ConfirmationSettingsPanel.axaml"));
        Assert.DoesNotContain("AskBeforeRemovingAction", panel);
        Assert.Contains("always ask", panel);
    }

    [Fact]
    public async Task RelationActions_AskEveryTime_DecliningKeepsThem()
    {
        BuilderFakeEngine fake = new();
        MainWindowViewModel vm = await RelationBuilderTests.CreateVmAsync(fake);
        await RelationBuilderTests.OpenAsync(vm, "Flare");
        await RelationBuilderTests.WaitForAsync(() => vm.RelationNodes.Count > 0);
        List<ConfirmRequest> asked = Decline(vm);

        // The bin of an action: asks, names the action and the relation, and never offers "Do not ask again".
        RelationNodeItem node = vm.RelationNodes[0];
        await vm.RemoveNodeCommand.ExecuteAsync(node);
        ConfirmRequest question = AssertDeleteQuestion(asked, "Flare");
        Assert.StartsWith("Remove the action", question.Title);
        Assert.Contains("Ctrl+Z", question.Message);
        await vm.RemoveNodeCommand.ExecuteAsync(node);
        Assert.Equal(2, asked.Count);

        await vm.DeleteSelectedRelationCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, "Flare");
        await vm.RemoveAllRelationGroupsCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, "Flare");

        // Several actions: the count.
        vm.SetRelationNodeSelection(vm.RelationNodes);
        if (vm.RelationNodeSelectionCount > 1)

        {
            await vm.DeleteSelectedRelationNodesCommand.ExecuteAsync(null);
            Assert.Contains(vm.RelationNodeSelectionCount.ToString(System.Globalization.CultureInfo.InvariantCulture), AssertDeleteQuestion(asked, string.Empty).Title);
        }

        Assert.DoesNotContain(fake.Calls, c => AxisTuningTests.Seq(c, "relations", "item", "remove") || AxisTuningTests.Seq(c, "relations", "mass", "delete") ||
                                               AxisTuningTests.Seq(c, "relations", "group", "remove"));
        Assert.True(vm.RelationNodes.Count > 0);
        Assert.Contains(vm.Relations, r => r.Name == "Flare");

        // Yes: the action goes (and Ctrl+Z undoes it, as before).
        vm.ConfirmHandler = _ => Task.FromResult(true);
        await vm.RemoveNodeCommand.ExecuteAsync(vm.RelationNodes[0]);
        Assert.Contains(fake.Calls, c => AxisTuningTests.Seq(c, "relations", "item", "remove"));
    }

    [Fact]
    public async Task BindChanges_AskEveryTime_DecliningKeepsTheBind()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base" };
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);
        List<ConfirmRequest> asked = Decline(vm);
        BindListItem pitch = vm.Binds.Single(b => b.RelationName == "Pitch");

        await vm.UnbindSelectedInputCommand.ExecuteAsync(null);
        ConfirmRequest unbind = AssertDeleteQuestion(asked, "Unbind");
        Assert.Contains("JOY_Y", unbind.Title + unbind.Message);
        Assert.Contains("Pitch", unbind.Message);

        await vm.ClearSelectedInputCommand.ExecuteAsync(null);
        Assert.Contains("JOY_Y", AssertDeleteQuestion(asked, "Pitch").Message);
        await vm.ClearSelectedBindCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, "Pitch");
        await vm.ClearModifiersFromSelectedBindCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, "Pitch");
        await vm.RemoveModifierFromSelectedBindCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, "Pitch");
        await vm.DeleteBindRelationCommand.ExecuteAsync(pitch);
        AssertDeleteQuestion(asked, "Pitch");

        // A device: its binds, modifiers, device axis curves and detent calibrations are named.
        vm.DeviceRemoveName = AxisTuningTests.Stick;
        await vm.RemoveDeviceFromProfileCommand.ExecuteAsync(null);
        ConfirmRequest device = AssertDeleteQuestion(asked, "Test Stick");
        Assert.Contains("device axis curves", device.Message);
        Assert.Contains("detent calibrations", device.Message);

        await vm.DcsFfbClearAllCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, string.Empty);

        Assert.DoesNotContain(fake.Calls, c => AxisTuningTests.Seq(c, "binds", "unbind") || AxisTuningTests.Seq(c, "binds", "clear") ||
                                               AxisTuningTests.Seq(c, "binds", "modifier", "remove") || AxisTuningTests.Seq(c, "relations", "mass", "delete") ||
                                               AxisTuningTests.Seq(c, "devices", "remove"));

        Assert.True(vm.Binds.Single(b => b.RelationName == "Pitch").HasBind);

        // Yes: the bind goes.
        vm.ConfirmHandler = _ => Task.FromResult(true);
        await vm.UnbindSelectedInputCommand.ExecuteAsync(null);
        Assert.Contains(fake.Calls, c => AxisTuningTests.Seq(c, "binds", "unbind"));
    }

    [Fact]
    public async Task AxisCurveRemove_Asks_DecliningKeepsTheCurve()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "device", RelationCurve = "inv=0;sl=0;dz=0.08;sx=1;sy=1;cv=0.2" };
        fake.Scopes["device"] = "inv=0;sl=0;dz=0.08;sx=1;sy=1;cv=0.2";
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);
        List<ConfirmRequest> asked = Decline(vm);
        await AxisTuningTests.SelectScopeAsync(vm, "device");
        Assert.True(vm.CanClearAxisTuning);

        await vm.ClearAxisTuningCommand.ExecuteAsync(null);
        Assert.Contains("Device axis curve", AssertDeleteQuestion(asked, string.Empty).Title);
        Assert.DoesNotContain(fake.Calls, c => AxisTuningTests.Seq(c, "binds", "tuning", "clear"));
    }

    [Fact]
    public async Task Settings_Resets_And_Lists_AskToo()
    {
        AxisTuningFakeEngine fake = new() { RelationSource = "base" };
        MainWindowViewModel vm = await AxisTuningTests.CreateLoadedVmAsync(fake);
        List<ConfirmRequest> asked = Decline(vm);

        await vm.ClearLayoutPreferencesCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, string.Empty);
        await vm.ResetNavPagesCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, string.Empty);
        await vm.ResetHudLayoutCommand.ExecuteAsync(null);
        AssertDeleteQuestion(asked, string.Empty);
        Assert.DoesNotContain(fake.Calls, c => AxisTuningTests.Seq(c, "arrange", "prefs", "clear"));

        // The editors with their own Save ask too (FFB graph, vJoy steps): no handler in tests means no question.
        FfbGraphEditorViewModel graph = vm.FfbGraphEditor;
        Assert.NotNull(graph.ConfirmDelete);
    }

    [Fact]
    public async Task DeleteQuestion_IsNeverSwitchedOff_ByAnOldDoNotAskAgain()
    {
        BuilderFakeEngine fake = new();
        MainWindowViewModel vm = await RelationBuilderTests.CreateVmAsync(fake);
        await RelationBuilderTests.OpenAsync(vm, "Flare");
        await RelationBuilderTests.WaitForAsync(() => vm.RelationNodes.Count > 0);
        // An old "Do not ask again" of the action's x (list-preferences.json before 2.7.10) is ignored.
        vm.SetConfirmationAsked("relations.remove-action", false);
        List<ConfirmRequest> asked = Decline(vm);
        await vm.RemoveNodeCommand.ExecuteAsync(vm.RelationNodes[0]);
        AssertDeleteQuestion(asked, "Flare");
    }

    private static List<ConfirmRequest> Decline(MainWindowViewModel vm)
    {
        List<ConfirmRequest> asked = [];
        vm.ConfirmHandler = request =>
        {
            asked.Add(request);
            return Task.FromResult(false);
        };
        return asked;
    }

    private static ConfirmRequest AssertDeleteQuestion(List<ConfirmRequest> asked, string names)
    {
        Assert.NotEmpty(asked);
        ConfirmRequest last = asked[^1];
        Assert.True(last.IsDelete, "asked with the bin: " + last.Title);
        Assert.True(last.IsDanger);
        Assert.Equal(string.Empty, last.DontAskKey);
        if (names.Length > 0)
            Assert.Contains(names, last.Title + " " + last.Message);
        asked.Clear();
        asked.Add(last);
        return last;
    }

    private static string GuiFolder()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "gui", "JoyPro.Gui");
    }

    private static IEnumerable<string> AxamlFiles() =>
        Directory.GetFiles(GuiFolder(), "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) &&
                        !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar));
}
