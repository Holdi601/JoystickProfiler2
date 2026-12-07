using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using JoyPro.Setup;

namespace JoyPro.Gui.Models;

// Items of the Setup wizard (SetupWizardViewModel, docs/setup-wizard.md).

public sealed partial class SetupStepItem : ObservableObject
{
    public SetupStepItem(int index, string title)
    {
        Index = index;
        Title = title;
    }

    public int Index { get; }

    public string Number => (Index + 1).ToString();

    public string Title { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodo))]
    private bool isCurrent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodo))]
    private bool isDone;

    public bool IsTodo => !IsCurrent && !IsDone;
}

public sealed partial class SetupGameChoice : ObservableObject
{
    public SetupGameChoice(string gameId, string name, bool watched, bool started = true)
    {
        GameId = gameId;
        Name = name;
        Watched = watched;
        Started = started;
        // Ticked: watched and started once (a game never started has no control files to set up yet).
        isChosen = watched && started;
    }

    public string GameId { get; }

    public string Name { get; }

    public bool Watched { get; }

    public bool Started { get; }

    // (plain words: "watched" was JoyPro's word for the Start page's game list - walkthrough 2026-11-29)
    public string Hint => !Started ? T("not started yet") : Watched ? string.Empty : T("not on your Start page");

    public bool HasHint => Hint.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AsksAboutBinds))]
    private bool isChosen;

    // ---- the binds the game already has (engine setup games: "game" = binds of the user's own, not in the profile) ----

    // How many binds the game has of its own (0: none, or they are in the profile already): then the wizard asks what
    // to do with them (owner list 2026-11-28 item 12).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOwnBinds), nameof(AsksAboutBinds), nameof(OwnBindsText))]
    private int ownBinds;

    public bool HasOwnBinds => OwnBinds > 0;

    // The question shows under a ticked game with binds of its own that are not taken into JoyPro yet.
    public bool AsksAboutBinds => IsChosen && HasOwnBinds && !Imported;

    public string OwnBindsText => Plural("{0} already has {1} bind of yours. What should JoyPro do with it?", "{0} already has {1} binds of yours. What should JoyPro do with them?", OwnBinds, Name, OwnBinds);

    // ---- per aircraft (DCS keeps binds per aircraft): the game's answer holds for every aircraft; each aircraft with
    // binds of its own can have its own answer (keep the F-16's, JoyPro's layout for the A-10C, leave the Mi-24P out) ----

    public ObservableCollection<SetupAircraftBinds> AircraftBinds { get; } = [];

    // Asked per aircraft only when the binds sit in two or more aircraft.
    public bool HasAircraftBinds => AircraftBinds.Count > 1;

    public string AircraftBindsHeader
    {
        get
        {
            int own = AircraftBinds.Count(a => a.HasOwnChoice);
            string header = Plural("Change it per aircraft ({0} aircraft with binds)", "Change it per aircraft ({0} aircraft with binds)", AircraftBinds.Count, AircraftBinds.Count);
            return own == 0 ? header : header + " · " + Plural("{0} with its own answer", "{0} with their own answer", own, own);
        }
    }

    // The aircraft's binds per aircraft key (DCS: the aircraft folder, seats folded into their aircraft).
    public void SetAircraftBinds(IEnumerable<(string Key, string Name, int Binds)> aircraft)
    {
        AircraftBinds.Clear();
        foreach ((string key, string name, int binds) in aircraft.OrderByDescending(a => a.Binds).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            SetupAircraftBinds row = new(key, name, binds);
            row.Changed = () =>
            {
                OnPropertyChanged(nameof(AircraftBindsHeader));
                OnPropertyChanged(nameof(TakesPart));
                Changed?.Invoke();
            };
            AircraftBinds.Add(row);
        }
        OnPropertyChanged(nameof(HasAircraftBinds));
        OnPropertyChanged(nameof(AircraftBindsHeader));
    }

    // The answer that holds for one aircraft (its own, else the game's). An aircraft without binds of its own takes the
    // game's answer too (ignore the game = every aircraft of it is left out, except the ones with an answer of their own).
    public string ChoiceFor(string aircraft)
    {
        if (!HasOwnBinds)
            return Own;
        SetupAircraftBinds? row = AircraftBinds.FirstOrDefault(a => string.Equals(a.Key, aircraft, StringComparison.OrdinalIgnoreCase));
        return row?.Choice.Id is { Length: > 0 } own ? own : BindsChoice;
    }

    // An aircraft of the game is planned and written (not "ignore").
    public bool IncludesAircraft(string aircraft) => ChoiceFor(aircraft) != Ignore;

    // Some aircraft are left out while the game takes part: the plan and the write name the rest.
    public bool LeavesAircraftOut => HasOwnBinds && TakesPart && (BindsChoice == Ignore || AircraftBinds.Any(a => a.Choice.Id == Ignore));

    // The aircraft whose binds come into JoyPro (Keep); null = the whole game (every aircraft keeps its binds).
    public IReadOnlyList<string>? KeptAircraft()
    {
        if (!HasAircraftBinds)
            return BindsChoice == Keep ? null : [];
        List<string> kept = AircraftBinds.Where(a => ChoiceFor(a.Key) == Keep).SelectMany(a => a.Folders).ToList();
        return kept.Count == AircraftBinds.Sum(a => a.Folders.Count) && BindsChoice == Keep ? null : kept;
    }

    // keep: the game's binds come into JoyPro as they are (import), the layout only fills the gaps; ignore: the game is
    // left out of this layout; own: JoyPro proposes its own layout (the game's binds are replaced when it is written).
    public const string Keep = "keep";
    public const string Ignore = "ignore";
    public const string Own = "own";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeepsBinds), nameof(IgnoresGame), nameof(ProposesLayout))]
    private string bindsChoice = Keep;

    public bool KeepsBinds
    {
        get => BindsChoice == Keep;
        set
        {
            if (value)
                BindsChoice = Keep;
        }
    }

    public bool IgnoresGame
    {
        get => BindsChoice == Ignore;
        set
        {
            if (value)
                BindsChoice = Ignore;
        }
    }

    public bool ProposesLayout
    {
        get => BindsChoice == Own;
        set
        {
            if (value)
                BindsChoice = Own;
        }
    }

    // The game takes part in the layout: ticked, and not "Ignore this game" (asked only when it has binds of its own),
    // unless an aircraft of it has an answer of its own that is not "ignore".
    public bool TakesPart => IsChosen && !(HasOwnBinds && BindsChoice == Ignore && !AircraftBinds.Any(a => a.Choice.Id is Keep or Own));

    // "Keep my binds": its import ran (the question is answered, the plan keeps those binds).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AsksAboutBinds))]
    private bool imported;

    // The quick path asks only for the ticked games (they are not shown as a list there).
    partial void OnBindsChoiceChanged(string value) => Changed?.Invoke();

    partial void OnIsChosenChanged(bool value) => Changed?.Invoke();

    internal Action? Changed { get; set; }
}

// One aircraft of a game with binds of the user's own (the setup's first step, "Change it per aircraft"): its binds and
// its own answer ("" = the game's answer).
public sealed partial class SetupAircraftBinds : ObservableObject
{
    // (made per row: the texts in the language of the moment)
    private static IReadOnlyList<SetupRoleOption> NewChoices() =>
    [
        new(string.Empty, T("Same as the game")),
        new(SetupGameChoice.Keep, T("Keep my binds")),
        new(SetupGameChoice.Ignore, T("Ignore this aircraft")),
        new(SetupGameChoice.Own, T("JoyPro's own layout"))
    ];

    public SetupAircraftBinds(string key, string name, int binds, IReadOnlyList<string>? folders = null)
    {
        Key = key;
        Name = name;
        Binds = binds;
        Folders = folders is { Count: > 0 } ? folders : [key];
        ChoiceList = NewChoices();
        choice = ChoiceList[0];
    }

    // The aircraft (DCS: the folded key, seats in it) and the game's folders of it (DCS: one per seat).
    public string Key { get; }

    public string Name { get; }

    public int Binds { get; }

    public IReadOnlyList<string> Folders { get; internal set; }

    public string BindsText => Plural("{0} bind", "{0} binds", Binds);

    public IReadOnlyList<SetupRoleOption> ChoiceList { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOwnChoice))]
    private SetupRoleOption choice;

    public bool HasOwnChoice => Choice.Id.Length > 0;

    internal Action? Changed { get; set; }

    partial void OnChoiceChanged(SetupRoleOption value) => Changed?.Invoke();
}

// One game on the wizard's last screen: write the layout into it now (with the game's backup first).
public sealed partial class SetupWriteGameItem : ObservableObject
{
    public SetupWriteGameItem(string gameId, string name)
    {
        GameId = gameId;
        Name = name;
    }

    public string GameId { get; }

    public string Name { get; }

    public string WriteText => T("Write to {0}", Name);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private string result = string.Empty;

    public bool HasResult => Result.Length > 0;

    [ObservableProperty]
    private bool failed;

    [ObservableProperty]
    private bool isWriting;
}

public sealed record SetupRoleOption(string Id, string Title)
{
    public override string ToString() => Title;
}

public sealed partial class SetupDeviceItem : ObservableObject
{
    public SetupDeviceItem(SetupDevice device, int inputs, IReadOnlyList<SetupRoleOption> roles)
    {
        Device = device;
        Inputs = inputs;
        Roles = roles;
        selectedRole = roles.FirstOrDefault(r => r.Id == device.Role) ?? roles.Last();
        Grips = device.Grips.Select(g => new SetupRoleOption(g.Id, g.Name)).ToList();
        // (a base with its stock grip shows that grip picked, never an empty "Pick the grip" box: walkthrough 2026-11-29)
        selectedGrip = Grips.FirstOrDefault(g => g.Id == device.Grip) ?? (device.NeedsGrip ? null : Grips.FirstOrDefault(g => g.Id == device.ModelId));
    }

    public SetupDevice Device { get; }

    public string Name => SetupRoles.Short(Device);

    public string Details
    {
        get
        {
            List<string> parts = [KindName(Device.Kind)];
            if (Device.Hand.Length > 0 && Device.Hand != "none")
                parts.Add(Device.Hand switch { "left" => T("left hand"), "right" => T("right hand"), "either" => T("either hand"), _ => Device.Hand });
            if (Device.ForceFeedback)
                parts.Add(T("force feedback"));
            if (Device.Generic)
                parts.Add(T("not in the catalog"));
            parts.Add(T("{0} inputs", Inputs));
            if (!Device.Connected)
                parts.Add(T("not connected"));
            return string.Join(" | ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        }
    }

    public string Reason => JoyPro.Gui.Services.EngineText.Tr(Device.Reason);

    // The device kind of the catalog in the app's language.
    private static string KindName(string kind) => kind switch
    {
        "stick" => T("stick"), "throttle" => T("throttle"), "pedals" => T("pedals"), "collective" => T("collective"), "panel" => T("panel"),
        "mfd" => T("MFD"), "yoke" => T("yoke"), "quadrant" => T("throttle quadrant"), "buttonbox" => T("button box"), "keyboard" => T("keyboard"),
        _ => kind
    };

    public int Inputs { get; }

    // The small picture of the row: the model's picture (own / original, DevicePictureItem) or JoyPro's drawing.
    [ObservableProperty]
    private DevicePictureItem? picture;

    [ObservableProperty]
    private JoyPro.DeviceReference.DeviceSchematic? drawing;

    public IReadOnlyList<SetupRoleOption> Roles { get; }

    public IReadOnlyList<SetupRoleOption> Grips { get; }

    // A real choice of grips on this base (more than its own stock grip), or a base that needs one.
    public bool HasGrips => Device.NeedsGrip || Grips.Any(g => g.Id != Device.ModelId);

    public bool NeedsGrip => Device.NeedsGrip && SelectedGrip == null;

    // (2.7.7) "I swap grips on this base between aircraft": a base with a choice of grips (unticked by default).
    public bool CanSwapGrips => HasGrips && Grips.Count > 1;

    [ObservableProperty]
    private bool swapsGrips;

    // The user ticked or unticked the switch (not set while the row is built).
    public Action? SwapPicked { get; set; }

    partial void OnSwapsGripsChanged(bool value) => SwapPicked?.Invoke();

    public bool IsChanged => SelectedRole != null && SelectedRole.Id != Device.ProposedRole;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged))]
    private SetupRoleOption? selectedRole;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsGrip))]
    private SetupRoleOption? selectedGrip;

    public Action? Changed { get; set; }

    // The user picked a grip (not set while the row is built): remembered for the device, the list detected again.
    public Action? GripPicked { get; set; }

    partial void OnSelectedRoleChanged(SetupRoleOption? value)
    {
        if (value != null)
            Device.Role = value.Id;
        Changed?.Invoke();
    }

    partial void OnSelectedGripChanged(SetupRoleOption? value)
    {
        Device.Grip = value?.Id ?? string.Empty;
        Changed?.Invoke();
        if (value != null)
            GripPicked?.Invoke();
    }
}

// An aircraft of the chosen games (engine setup aircraft): its key, the name a person reads (DCS's module name, the
// cockpit database's name, a game's own name), its module, whether that module is on this PC, its rank among the popular
// DCS modules (-1: none) and whether it is a second seat (it comes with its module).
public sealed record SetupAircraftItem(string Key, string Game, string ClassTitle, string Name = "", string Module = "", bool Installed = false, int Popular = -1, bool Seat = false)
{
    public string Display => Game == Key ? T("{0} (game)", Name.Length > 0 ? Name : Key) : Name.Length > 0 ? Name : Key;

    public string Details => (Game == Key ? T("one setup for the whole game") : Game) + " | " + T(ClassTitle);

    public override string ToString() => Display;
}

// One answer of the quick path's "Which aircraft do you fly?": a plane by the name a person reads, with the keys it
// stands for (its seats and same-named variants come with it).
public sealed partial class SetupAircraftPick : ObservableObject
{
    public SetupAircraftPick(string name, IReadOnlyList<string> keys, bool installed, int popular, string game = "DCS")
    {
        Name = name;
        Keys = keys;
        Installed = installed;
        Popular = popular;
        Game = game;
    }

    public string Name { get; }

    // The game it belongs to (the tree's game row).
    public string Game { get; }

    public IReadOnlyList<string> Keys { get; }

    public bool Installed { get; }

    public int Popular { get; }

    public string Hint => Installed ? T("on this PC") : string.Empty;

    public bool HasHint => Installed;

    [ObservableProperty]
    private bool isChosen;

    public Action? Changed { get; set; }

    partial void OnIsChosenChanged(bool value) => Changed?.Invoke();

    // The user's priority for it (0 = none given: after the ranked ones; 1 = the most important; the same = equal).
    [ObservableProperty]
    private int rank;

    public override string ToString() => Name;
}

// One rank of the priority list; the aircraft in it count the same.
public sealed partial class SetupTierItem : ObservableObject
{
    public ObservableCollection<SetupAircraftItem> Aircraft { get; } = [];

    [ObservableProperty]
    private int rank;

    public string Title => T("Priority {0}{1}", Rank, (Aircraft.Count > 1 ? " (equal)" : string.Empty));

    partial void OnRankChanged(int value) => OnPropertyChanged(nameof(Title));

    public void Refresh() => OnPropertyChanged(nameof(Title));
}

// One input of a device in the review: what the plan puts on it (one row per relation).
public sealed class SetupReviewRow
{
    public SetupReviewRow(SetupPlanRelation relation, bool plain = false, string nameOverride = "")
    {
        Relation = relation;
        Plain = plain;
        this.nameOverride = nameOverride ?? string.Empty;
    }

    // The quick review's own name for the row (an aircraft's only throttle lever is "Throttle", not "Throttle right").
    private readonly string nameOverride;

    // The quick path: reasons without JoyPro's planning words ("a fitting position (preference 4)").
    public bool Plain { get; }

    public SetupPlanRelation Relation { get; }

    // The number of its control on the review's picture (0 = no spot: the device has no drawing, or the control none).
    public int Spot { get; init; }

    public bool HasSpot => Spot > 0;

    public string SpotText => Spot > 0 ? Spot.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

    // In plain words: "Hat 1 down + JoyPro Shift", "TMS hat down" or the printed label (never an input or control id).
    // The quick path: what the user holds, in the plainest words: an axis by its part ("Twist", not "Z rotation"), a
    // button by its printed label (L1, Square), else its number ("Hat 1 left", never the catalog's "Trim hat left" for a
    // hat that does no trim in this game).
    public string Input => (Plain ? PlainInput : JoyPro.Gui.Services.ReadableNames.Input(Relation.Input)) + (Relation.Modifier.Length > 0 ? " + " + Relation.Modifier : string.Empty);

    public string Control => !Plain ? FullControl : PlainControl;

    private string FullControl => JoyPro.Gui.Services.ReadableNames.Control(Relation.Control, Relation.Label);

    private string PlainInput
    {
        get
        {
            string input = JoyPro.Gui.Services.ReadableNames.Input(Relation.Input);
            if (Relation.Label.Trim().Length > 0 || (Relation.IsAxis && Relation.Control.Length > 0))
                return FullControl.Length > 0 ? FullControl : input;
            return input;
        }
    }

    // The second line of the quick path: the part's name when it says more than the first line ("Trigger first stage"
    // under "Button 1"); never a hat's catalog name.
    private string PlainControl
    {
        get
        {
            if (Relation.IsAxis || Relation.Label.Trim().Length > 0 || Relation.Control.Contains(".hat", StringComparison.Ordinal))
                return string.Empty;
            string control = FullControl;
            return string.Equals(control, PlainInput, StringComparison.OrdinalIgnoreCase) ? string.Empty : control;
        }
    }

    // One game and aircraft picked in the review (not "All"): the game's own name of the command at this position and what
    // it does (plan JSON GameTitle / GameDescription); empty = not known, then the relation name.
    public string GameTitle { get; init; } = string.Empty;

    public string GameDescription { get; init; } = string.Empty;

    public string Description => GameDescription;

    // "All aircraft" with several relations on one input: whom this one is for ("for helicopters", "for 14 aircraft").
    public string Scope { get; init; } = string.Empty;

    public bool HasScope => Scope.Length > 0;

    public bool HasDescription => GameDescription.Length > 0 && !string.Equals(GameDescription, GameTitle, StringComparison.OrdinalIgnoreCase);

    // The quick path: the game's function in plain words, in the language shown ("GearIn [A-10C, AJS37 +52]" -> "Landing
    // gear up", "TrimRudderLeft" -> "Trim rudder left"): never a slot id, never the list of aircraft in brackets.
    public string Name => (Plain ? (nameOverride.Length > 0 ? nameOverride : JoyPro.Gui.Services.FunctionNames.Plain(Relation.Name, Relation.Function))
                              : GameTitle.Length > 0 ? GameTitle : Relation.Name) +
                          (Relation.Removed ? T(" (removed)") : string.Empty);

    // "GearIn [A-10C, A-10C II, AJS37 +52]" -> "GearIn": the plan's relation name without the aircraft it is split for.
    internal static string WithoutAircraft(string name) =>
        System.Text.RegularExpressions.Regex.Replace(name ?? string.Empty, @"\s*\[[^\[\]]*\]\s*$", string.Empty).Trim();

    // "TrimRudderLeft" -> "Trim rudder left", "Gear TOGGLE (GearIn)" -> "Gear toggle", "Autopilot - Pitch ON" ->
    // "Autopilot - Pitch on", "FBW_Disconnect" -> "FBW disconnect", "SPACE_GEAR_DOWN" -> "Gear down"; short capitals
    // (EXT, TMS) stay.
    internal static string PlainName(string name)
    {
        string text = System.Text.RegularExpressions.Regex.Replace(WithoutAircraft(name), @"\s*\([^()]*\)\s*$", string.Empty).Trim();
        if (text.Length == 0)
            return name ?? string.Empty;
        // A slot written with underscores (Star Citizen's SPACE_ actions, "FBW_Disconnect", "Trim_NoseDown"): words.
        if (text.Contains('_', StringComparison.Ordinal))
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, @"^space_", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            string[] words = text.Split('_', StringSplitOptions.RemoveEmptyEntries);
            text = string.Join(" ", words.Select(w => w.Length > 1 && w.All(char.IsUpper) && w.Length >= 4 ? w.ToLowerInvariant() : w));
            if (text.Length == 0)
                return name ?? string.Empty;
        }
        // An id written together: split before each capital that follows a small letter or digit.
        if (!text.Contains(' ', StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(text, @"[a-z][A-Z]"))
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
            string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 1; i < parts.Length; i++)
            {
                if (parts[i].Length > 1 && parts[i].Skip(1).All(char.IsLower))
                    parts[i] = char.ToLowerInvariant(parts[i][0]) + parts[i][1..];
            }
            text = string.Join(" ", parts);
        }
        // Shouted words (TOGGLE, ON, OFF) in small letters; short abbreviations stay.
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\b[A-Z]{2,}\b", m =>
            m.Value is "ON" or "OFF" || m.Value.Length >= 4 ? m.Value.ToLowerInvariant() : m.Value);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    public string Category => JoyPro.Gui.Services.EngineText.Tr(SetupImportance.CategoryTitle(Relation.Category.Length > 0 ? Relation.Category : SetupImportance.Systems));

    public string Reason => Relation.Kept ? T("your bind, kept") : Plain ? PlainReason(Relation.Reason) : JoyPro.Gui.Services.EngineText.Tr(Relation.Reason);

    internal static string PlainReason(string reason)
    {
        if (System.Text.RegularExpressions.Regex.IsMatch(reason ?? string.Empty, @"^a fitting position \(preference \d+\)$"))
            return T("a good place for it");
        return JoyPro.Gui.Services.EngineText.Tr(reason ?? string.Empty);
    }

    public string Aircraft => Relation.Aircraft.Count <= 3 ? string.Join(", ", Relation.Aircraft) : string.Join(", ", Relation.Aircraft.Take(3)) + " +" + (Relation.Aircraft.Count - 3);

    public bool IsKept => Relation.Kept;

    public bool IsRemoved => Relation.Removed;

    public override string ToString() => Relation.Name;
}

public sealed class SetupQualityRow
{
    public SetupQualityRow(SetupQuality quality)
    {
        Quality = quality;
    }

    public SetupQuality Quality { get; }

    public string Aircraft => Quality.Aircraft + (Quality.Game != "DCS" && Quality.Game != Quality.Aircraft ? " (" + Quality.Game + ")" : string.Empty);

    public string Priority => Quality.Tier >= 0 ? T("Priority {0}", (Quality.Tier + 1)) : T("not listed");

    public string Score => Quality.Score.ToString("0") + " %";

    public double ScoreValue => Quality.Score;

    public string Placed => T("{0} / {1} placed", Quality.Placed, Quality.Total);

    public string Essential => T("{0} / {1} essential", Quality.EssentialPlaced, Quality.EssentialTotal);
}

public sealed class SetupNotPlacedRow
{
    public SetupNotPlacedRow(SetupNotPlaced item, bool plain = false)
    {
        Item = item;
        Plain = plain;
    }

    public SetupNotPlaced Item { get; }

    // The quick path: plain reasons (no "flight axes only take their own functions").
    public bool Plain { get; }

    public string Name => Plain ? JoyPro.Gui.Services.FunctionNames.Plain(Item.Relation, Item.Function) : Item.Relation;

    // The quick review's "important, no room": an essential of the aircraft that nothing else covers and that is no
    // hardware limit (a T.Flight has no spare lever for the propeller and mixture: the game has keys for them).
    public bool IsImportantGap => Item.Essential && !HardwareLimit(Item);

    // An extra lever the devices do not have (a second engine, the propeller, mixture, a wheel brake axis): not a gap
    // of the setup. The flight axes themselves (pitch, roll, rudder, collective) always count.
    internal static bool HardwareLimit(SetupNotPlaced item)
    {
        string reason = item.Reason ?? string.Empty;
        if (!reason.StartsWith("no fitting axis", StringComparison.Ordinal) && !reason.StartsWith("no axis on the devices", StringComparison.Ordinal))
            return false;
        string id = (item.Function ?? string.Empty).Trim().ToLowerInvariant();
        return id is not ("pitch" or "roll" or "rudder" or "yaw" or "collective") && !id.StartsWith("cyclic", StringComparison.Ordinal);
    }

    public string Category => JoyPro.Gui.Services.EngineText.Tr(SetupImportance.CategoryTitle(Item.Category.Length > 0 ? Item.Category : SetupImportance.Systems));

    // (the quick path: a lever the devices do not have is said to be normal, not a missing place)
    public string Reason => !Plain ? ClearReason(Item.Reason)
        : HardwareLimit(Item) ? T("Your stick has no spare lever for it. That is normal: the game has keys for it too.")
        : PlainReason(Item.Reason);

    // The wizard's review: why a function found no place, in plain words (the planner's words are for the planner:
    // "no hat with the free press direction for its set (SLEW)"); a reason without a plain form stays the engine's.
    internal static string ClearReason(string reason)
    {
        string text = reason ?? string.Empty;
        System.Text.RegularExpressions.Match set = System.Text.RegularExpressions.Regex.Match(text, @"^no hat with the free \w+ direction for its set \((?<set>[^)]+)\)");
        if (set.Success)
            return T("It belongs on one hat together with the other {0} functions, and no hat had all of them free.", set.Groups["set"].Value);
        System.Text.RegularExpressions.Match taken = System.Text.RegularExpressions.Regex.Match(text, @"^every fitting input is taken by more important functions of (?<who>.+?) \(best: (?<input>.+) = (?<by>[^=]+)\)$");
        if (taken.Success)
            return T("Every button that fits is already used by a more important function of {0} (the best one has {1}).", taken.Groups["who"].Value == "the same aircraft" ? T("the same aircraft") : taken.Groups["who"].Value, taken.Groups["by"].Value.Trim());
        System.Text.RegularExpressions.Match axisTaken = System.Text.RegularExpressions.Regex.Match(text, @"^every fitting axis is taken by more important functions of (?<who>.+?) \(best: (?<input>.+) = (?<by>[^=]+)\)$");
        if (axisTaken.Success)
            return T("Every axis that fits is already used by a more important function of {0} (the best one has {1}).", axisTaken.Groups["who"].Value == "the same aircraft" ? T("the same aircraft") : axisTaken.Groups["who"].Value, axisTaken.Groups["by"].Value.Trim());
        System.Text.RegularExpressions.Match other = System.Text.RegularExpressions.Regex.Match(text, @"^every fitting (?<kind>input|axis) is taken by a function of another aircraft you didn't pick \(best: (?<input>.+) = (?<by>[^=]+)\)$");
        if (other.Success)
            return other.Groups["kind"].Value == "axis"
                ? T("Every axis that fits is already used by a function of an aircraft you didn't pick (the best one has {0}).", other.Groups["by"].Value.Trim())
                : T("Every button that fits is already used by a function of an aircraft you didn't pick (the best one has {0}).", other.Groups["by"].Value.Trim());
        if (text == "every fitting input is taken")
            return T("Every button that fits is already used by a more important function.");
        if (text.StartsWith("no fitting axis", StringComparison.Ordinal))
            return T("No free axis for it: the flight axes keep their own functions.");
        if (text.StartsWith("no fitting input (grips keep cockpit panel functions off", StringComparison.Ordinal))
            return T("No free button for it: cockpit panel functions stay off your stick and throttle, and no panel button was left.");
        System.Text.RegularExpressions.Match reach = System.Text.RegularExpressions.Regex.Match(text, @"^no (?<kind>axis|button) on the devices the hands reach for (?<what>.+)$");
        if (reach.Success)
            return reach.Groups["kind"].Value == "axis"
                ? T("None of the devices you use for {0} has an axis for it.", JoyPro.Gui.Services.EngineText.Tr(reach.Groups["what"].Value))
                : T("None of the devices you use for {0} has a button for it.", JoyPro.Gui.Services.EngineText.Tr(reach.Groups["what"].Value));
        if (text == "needs an MFD device")
            return T("It needs an MFD device (a frame with buttons around a screen).");
        return JoyPro.Gui.Services.EngineText.Tr(text);
    }

    internal static string PlainReason(string reason)
    {
        string text = reason ?? string.Empty;
        if (text.StartsWith("no fitting axis", StringComparison.Ordinal) || text.StartsWith("no axis on the devices", StringComparison.Ordinal))
            return T("no free lever or axis left for it");
        if (text.StartsWith("every fitting input is taken", StringComparison.Ordinal) || text.StartsWith("no fitting input", StringComparison.Ordinal) ||
            text.StartsWith("no button on the devices", StringComparison.Ordinal) || text.StartsWith("no hat with the free", StringComparison.Ordinal))
            return T("no free button left for it");
        return JoyPro.Gui.Services.EngineText.Tr(text);
    }

    // A function family the plan places another member of for the same aircraft (the wheel brake axes next to the wheel
    // brake button, a game's zoom buttons next to its zoom axis): the throttle (ThrottleLeft,
    // ThrottleRight, ThrottleLeftNonAB ... and the combined throttle), so a missing one-engine lever is no gap.
    internal static bool CoveredByPlan(SetupPlan plan, SetupNotPlaced item)
    {
        // A game's zoom buttons (IL-2 "Cockpit view: zoom in / out / reset") next to its placed zoom axis.
        if (SetupReviewRow.WithoutAircraft(item.Relation).Contains("zoom", StringComparison.OrdinalIgnoreCase) &&
            item.Aircraft.Count > 0 && item.Aircraft.All(a => plan.Quality.Any(q => string.Equals(q.Aircraft, a, StringComparison.OrdinalIgnoreCase) && string.Equals(q.Game, a, StringComparison.OrdinalIgnoreCase))) &&
            plan.Relations.Any(r => r.Device.Length > 0 && r.Input.Length > 0 && r.IsAxis && string.Equals(r.Function, "zoom", StringComparison.OrdinalIgnoreCase) && // nonloc
                                    item.Aircraft.All(a => r.Aircraft.Contains(a, StringComparer.OrdinalIgnoreCase) || r.Overlap.Contains(a, StringComparer.OrdinalIgnoreCase))))
            return true;
        string family = Family(item.Function.Length > 0 ? item.Function : item.Relation);
        if (family.Length == 0)
            return false;
        return plan.Relations.Any(r => r.Device.Length > 0 && r.Input.Length > 0 && Family(r.Function.Length > 0 ? r.Function : r.Name) == family &&
                                       (item.Aircraft.Count == 0 || item.Aircraft.All(a => r.Aircraft.Contains(a, StringComparer.OrdinalIgnoreCase) || r.Overlap.Contains(a, StringComparer.OrdinalIgnoreCase))));
    }

    private static string Family(string function)
    {
        string id = (function ?? string.Empty).Trim().ToLowerInvariant();
        if (id.StartsWith("throttle", StringComparison.Ordinal) && !id.Contains("button") && !id.Contains("detent"))
            return "throttle";
        // The wheel brakes: the toe brake axes are covered by the wheel brake button (IL-2 "Wheel brakes" on R3).
        return id.StartsWith("wheelbrake", StringComparison.Ordinal) ? "wheelbrake" : string.Empty;
    }

    public string Aircraft => Item.Aircraft.Count <= 3 ? string.Join(", ", Item.Aircraft) : string.Join(", ", Item.Aircraft.Take(3)) + " +" + (Item.Aircraft.Count - 3);
}

public sealed record SetupTargetItem(string Device, string Input, string Modifier, string Text)
{
    public override string ToString() => Text;
}

public sealed record SetupSheetItem(string Device, string Title, string File)
{
    // The device's picture alone with a numbered spot per control group that has a function (engine setup render --spots):
    // the review shows it next to the list, whose rows carry the same numbers.
    public string SpotsPicture { get; init; } = string.Empty;

    public double SpotsAspect { get; init; }

    public IReadOnlyList<SetupSpot> Spots { get; init; } = [];

    // (2.7.7) Drawn on the device's original / own picture (setup render --photo): the tables are on or beside it.
    public bool OnPhoto { get; init; }
}

// A numbered spot on the review's device picture: X / Y from 0 to 1 on the picture; the inputs of its control group.
public sealed record SetupSpot(int Number, string Title, double X, double Y, IReadOnlyList<string> Inputs);

// A game on the Start page's auto setup card (MainWindowViewModel.AutoSetupStart.cs): empty (nothing assigned), game (binds
// of the user's own in the game) or profile (already in the profile).
public sealed class AutoSetupGameItem
{
    public AutoSetupGameItem(string gameId, string name, string status, int gameBinds, int profileBinds)
    {
        GameId = gameId;
        Name = name;
        Status = status;
        GameBinds = gameBinds;
        ProfileBinds = profileBinds;
    }

    public string GameId { get; }

    public string Name { get; }

    public string Status { get; }

    public int GameBinds { get; }

    public int ProfileBinds { get; }

    public string Detail => Status == "game"
        ? Plural("{0} bind in the game", "{0} binds in the game", GameBinds, GameBinds)
        : Status == "profile" ? Plural("{0} bind in your profile", "{0} binds in your profile", ProfileBinds, ProfileBinds) : T("Nothing assigned yet");
}

// One number of modifiers of the plan page's "Cover more": what the plan would cover with it (important functions and all
// functions in %, -1 = not measured) and whether the plan has it now.
public sealed class SetupCoverageChoice
{
    public SetupCoverageChoice(int count, double essentials, double all, bool isCurrent, int planWith = -1)
    {
        Count = count;
        Essentials = essentials;
        All = all;
        IsCurrent = isCurrent;
        PlanWith = planWith < 0 ? count : planWith;
    }

    public int Count { get; }

    // The number of modifiers "Use this" makes the plan with: fewer when they reach as much (setup coverage's PlanWith).
    public int PlanWith { get; }

    public double Essentials { get; }

    public double All { get; }

    public bool IsCurrent { get; }

    public bool IsKnown => Essentials >= 0;

    public bool CanUse => !IsCurrent;

    public string Title => Count == 0 ? T("No modifier") : Plural("{0} modifier", "{0} modifiers", Count, Count);

    public string Text => !IsKnown ? T("not measured")
        : T("{0} % of the important functions, {1} % of all", Math.Round(Essentials).ToString("0", System.Globalization.CultureInfo.CurrentCulture),
            All < 0 ? "?" : Math.Round(All).ToString("0", System.Globalization.CultureInfo.CurrentCulture));

    public double EssentialsValue => Math.Max(0, Essentials);

    public string UseText => IsCurrent ? T("the plan now") : T("Use this");

    // "Use this": the plan again with this many modifiers (set by the wizard).
    public CommunityToolkit.Mvvm.Input.IAsyncRelayCommand? UseCommand { get; set; }
}

// One function with a toggle and a position each (gear, flaps, airbrake): automatic, one toggle button or separate
// extend / retract buttons (engine setup plan --action-style-for <function>=toggle|separate).
public sealed partial class SetupActionStyleRow : ObservableObject
{
    public SetupActionStyleRow(string function, string title, IReadOnlyList<SetupRoleOption> choices)
    {
        Function = function;
        Title = title;
        Choices = choices;
        selected = choices.FirstOrDefault();
    }

    public string Function { get; }

    public string Title { get; }

    public IReadOnlyList<SetupRoleOption> Choices { get; }

    [ObservableProperty]
    private SetupRoleOption? selected;

    public Action? Changed { get; set; }

    private bool silent;

    public void SetSilently(SetupRoleOption? value)
    {
        silent = true;
        Selected = value;
        silent = false;
    }

    partial void OnSelectedChanged(SetupRoleOption? value)
    {
        if (!silent)
            Changed?.Invoke();
    }
}

// (2.7.7) "Which grip do you fly the F/A-18C with?": one aircraft of the priority list on a base that takes several grips
// (a grip per aircraft, docs/setup-wizard.md "A grip per aircraft"); IsAlways: the one row of a base whose grip is the
// same for every aircraft ("Always this grip": not asked per aircraft).
public sealed partial class SetupAircraftGripItem : ObservableObject
{
    public SetupAircraftGripItem(string device, string deviceName, string aircraft, string aircraftName, IReadOnlyList<SetupRoleOption> grips, string? gripId, bool always)
    {
        Device = device;
        DeviceName = deviceName;
        Aircraft = aircraft;
        AircraftName = aircraftName;
        Grips = grips;
        IsAlways = always;
        selectedGrip = grips.FirstOrDefault(g => string.Equals(g.Id, gripId, StringComparison.OrdinalIgnoreCase));
    }

    public string Device { get; }

    public string DeviceName { get; }

    public string Aircraft { get; }

    public string AircraftName { get; }

    public IReadOnlyList<SetupRoleOption> Grips { get; }

    public bool IsAlways { get; }

    public bool IsPerAircraft => !IsAlways;

    public string Question => IsAlways ? T("Always this grip on the {0}:", DeviceName) : T("Which grip do you fly the {0} with?", AircraftName);

    [ObservableProperty]
    private SetupRoleOption? selectedGrip;

    // The user picked another grip (not set while the row is built).
    public Action<SetupAircraftGripItem>? Picked { get; set; }

    partial void OnSelectedGripChanged(SetupRoleOption? value)
    {
        if (value != null)
            Picked?.Invoke(this);
    }
}
