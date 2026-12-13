using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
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
