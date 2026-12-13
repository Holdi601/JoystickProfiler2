using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// "Follow the curve of" (GitHub #15, dual throttle): a relation follows another axis relation's curve (Throttle Right
// follows Throttle Left): it uses the leader's relation, game and aircraft curves and detent settings, a change saved on
// either changes both, and invert, the device axis curve and the detent calibration stay each lever's own (engine binds
// tuning link / unlink; binds tuning show's Link and Followers).
public sealed partial class MainWindowViewModel
{
    public ObservableCollection<AxisTuningCopyTarget> AxisTuningFollowTargets { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFollowAxisTuning))]
    private AxisTuningCopyTarget? axisTuningFollowTarget;

    // The relation this one follows ("" = none), and why the link does not hold ("" = it holds).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAxisTuningFollowing))]
    [NotifyPropertyChangedFor(nameof(IsAxisTuningFollowPickerShown))]
    [NotifyPropertyChangedFor(nameof(AxisTuningFollowText))]
    [NotifyPropertyChangedFor(nameof(CanFollowAxisTuning))]
    private string axisTuningLeader = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AxisTuningFollowText))]
    [NotifyPropertyChangedFor(nameof(IsAxisTuningLinkBroken))]
    private string axisTuningLinkProblem = string.Empty;

    // The relations that follow this one.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAxisTuningFollowers))]
    [NotifyPropertyChangedFor(nameof(AxisTuningFollowersText))]
    [NotifyPropertyChangedFor(nameof(CanFollowAxisTuning))]
    [NotifyPropertyChangedFor(nameof(IsAxisTuningFollowPickerShown))]
    private IReadOnlyList<string> axisTuningFollowers = [];

    public bool IsAxisTuningFollowing => AxisTuningLeader.Length > 0;

    // The picker: not while it follows one, nor while others follow it (no chains).
    public bool IsAxisTuningFollowPickerShown => AxisTuningLeader.Length == 0 && AxisTuningFollowers.Count == 0;

    public bool IsAxisTuningLinkBroken => AxisTuningLinkProblem.Length > 0;

    public bool HasAxisTuningFollowers => AxisTuningFollowers.Count > 0;

    // A relation others follow cannot follow one itself (no chains).
    public bool CanFollowAxisTuning => AxisTuningFollowTarget != null && AxisTuningLeader.Length == 0 && AxisTuningFollowers.Count == 0;

    public string AxisTuningFollowText => AxisTuningLeader.Length == 0 ? string.Empty
        : AxisTuningLinkProblem.Length > 0
            ? T("Follows the curve of {0}, but {1}: it uses its own curves now.", AxisTuningLeader, AxisTuningLinkProblem)
            : T("Follows the curve of {0}: its relation, game and aircraft curves and detent settings. A change saved here changes {0} too; invert, the device axis curve and the detent calibration stay this relation's own.", AxisTuningLeader);

    public string AxisTuningFollowersText => AxisTuningFollowers.Count == 0 ? string.Empty
        : T("Followed by {0}: a change saved here changes them too.", string.Join(", ", AxisTuningFollowers));

    // binds tuning show's Link { Leader, Valid, Problem } and Followers.
    private void ReadAxisTuningLink(JsonElement root)
    {
        string leader = string.Empty;
        string problem = string.Empty;
        if (root.TryGetProperty("Link", out JsonElement link) && link.ValueKind == JsonValueKind.Object)
        {
            leader = GetJsonString(link, "Leader");
            problem = GetJsonString(link, "Problem");
        }
        List<string> followers = [];
        if (root.TryGetProperty("Followers", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            followers.AddRange(list.EnumerateArray().Where(f => f.ValueKind == JsonValueKind.String).Select(f => f.GetString() ?? string.Empty).Where(f => f.Length > 0));
        AxisTuningLeader = leader;
        AxisTuningLinkProblem = problem;
        AxisTuningFollowers = followers;
        RebuildAxisTuningFollowTargets();
    }

    private void ClearAxisTuningLink()
    {
        AxisTuningLeader = string.Empty;
        AxisTuningLinkProblem = string.Empty;
        AxisTuningFollowers = [];
        AxisTuningFollowTargets.Clear();
        AxisTuningFollowTarget = null;
    }

    // The other bound axis relations, the other side first ("Throttle Right" -> "Throttle Left").
    private void RebuildAxisTuningFollowTargets()
    {
        string current = axisTuningRelation.Length > 0 ? axisTuningRelation : SelectedBind?.RelationName ?? string.Empty;
        string? previous = AxisTuningFollowTarget?.Relation;
        List<AxisTuningCopyTarget> targets = Binds
            .Where(b => b.IsAxisType && b.HasBind && !string.Equals(b.RelationName, current, StringComparison.OrdinalIgnoreCase) &&
                        !AxisTuningFollowers.Contains(b.RelationName, StringComparer.OrdinalIgnoreCase))
            .GroupBy(b => b.RelationName, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(b => b.RelationName, StringComparer.OrdinalIgnoreCase)
            .Select(b => new AxisTuningCopyTarget(b.RelationName, string.Join(" · ", new[] { b.RelationName, b.DeviceShort, b.InputLabel }.Where(t => !string.IsNullOrWhiteSpace(t)))))
            .ToList();
        AxisTuningFollowTargets.Clear();
        foreach (AxisTuningCopyTarget target in targets)
            AxisTuningFollowTargets.Add(target);
        AxisTuningFollowTarget = targets.FirstOrDefault(t => string.Equals(t.Relation, previous, StringComparison.OrdinalIgnoreCase)) ?? BestCopyTarget(current, targets);
    }

    [RelayCommand]
    private async Task FollowAxisTuningCurveAsync()
    {
        AxisTuningCopyTarget? target = AxisTuningFollowTarget;
        string relation = axisTuningRelation;
        if (target == null || relation.Length == 0 || !CanFollowAxisTuning)
            return;
        EngineCommandResult? result = await RunEngineAsync(["binds", "tuning", "link", relation, "--to", target.Relation], includeProfile: true, mutatesProfile: true,
            busyLabel: N("Saving axis tuning..."));
        if (result?.ExitCode != 0)
            return;
        StatusText = T("{0} follows the curve of {1} now. Ctrl+Z undoes it.", relation, target.Relation);
        await ReloadAxisTuningAsync();
    }

    [RelayCommand]
    private async Task StopFollowingAxisTuningCurveAsync()
    {
        string relation = axisTuningRelation;
        if (relation.Length == 0 || AxisTuningLeader.Length == 0)
            return;
        string leader = AxisTuningLeader;
        EngineCommandResult? result = await RunEngineAsync(["binds", "tuning", "unlink", relation], includeProfile: true, mutatesProfile: true,
            busyLabel: N("Saving axis tuning..."));
        if (result?.ExitCode != 0)
            return;
        StatusText = T("{0} follows {1} no more and keeps a copy of its curves. Ctrl+Z undoes it.", relation, leader);
        await ReloadAxisTuningAsync();
    }
}
