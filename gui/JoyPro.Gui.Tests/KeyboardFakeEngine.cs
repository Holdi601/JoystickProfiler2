using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.DeviceReference;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.ViewModels;

namespace JoyPro.Gui.Tests;

// A pilot who flies the F-16 with many keys: 90 relations on the keyboard and the mouse (three spellings of the keys,
// Ctrl, Shift, Alt and a stick button as modifiers), some of them for the A-10C and Star Citizen too. "binds set",
// "binds clear" and "binds extra" change the profile as the engine does.
[SupportedOSPlatform("windows")]
internal sealed class KeyboardFakeEngine(LayoutRedesignRenderTests.LayoutFakeEngine rest) : IEngineCliClient
{
    internal sealed class Row
    {
        public string Name = string.Empty;
        public string Group = string.Empty;
        public string[] Planes = [];
        public bool Axis;
        public List<(string Device, string Input, string[] Mods)> Binds = [];
    }

    public List<Row> Rows { get; } = Profile();

    public List<string[]> Changes { get; } = [];

    private static List<Row> Profile()
    {
        const string f16 = "DCS|F-16C_50", both = "DCS|F-16C_50;DCS|A-10C", all = "DCS|F-16C_50;DCS|A-10C;StarCitizen|StarCitizen", sc = "StarCitizen|StarCitizen";
        List<Row> rows = [];
        void Add(string group, string planes, params string[] binds)
        {
            foreach (string bind in binds)
            {
                string[] parts = bind.Split('=');
                string[] keys = parts[0].Split('+');
                bool mouse = keys[^1].StartsWith("MOUSE_", StringComparison.Ordinal);
                rows.Add(new Row
                {
                    Name = parts[1], Group = group, Planes = planes.Split(';'), Axis = keys[^1] is "MOUSE_X" or "MOUSE_Y" or "MOUSE_WHEEL",
                    Binds = [(mouse ? "Mouse" : "Keyboard", keys[^1], keys[..^1])]
                });
            }
        }
        Add("Views", all, "F1=Cockpit view", "F2=External view", "F3=Fly-by view", "F5=Nearest aircraft view", "F6=Released weapon view", "F7=Ground unit view", "F10=Theater map view", "F11=Free camera",
            "LCtrl+F11=Free camera (freeze)", "LCtrl+F1=Natural head movement", "NumPad5=Center view", "NumberPad8=View up", "NumPad2=View down", "Num4=View left", "NumPad6=View right", "NumberPadStar=Zoom in", "NumberPadSlash=Zoom out",
            "NumPadEnter=Zoom normal");
        Add("Weapons", f16, "Space=Weapon release", "Enter=Gun trigger, second detent", "M=Master arm", "J=Emergency jettison", "D1=Air to ground mode", "D2=Air to air mode", "D3=Dogfight override", "D4=Missile override",
            "LShift+D1=Nav mode", "LCtrl+J=Selective jettison", "RAlt+J=Ground jettison enable", "Shift A+Space=Missile step", "Shift A+D1=Laser arm");
        Add("Sensors", both, "T=TMS up", "G=TMS down", "F=TMS left", "H=TMS right", "I=DMS up", "K=DMS down", "J2=unused", "Semicolon=Radar cursor up", "Period=Radar cursor down", "Comma=Radar cursor left", "Minus=Radar cursor right",
            "LShift+T=Radar elevation up", "LShift+G=Radar elevation down", "LCtrl+T=Targeting pod power", "LCtrl+G=Ground moving target mode", "LAlt+T=Uncage seeker", "Shift A+T=SPI slew up", "Shift A+G=SPI slew down");
        Add("Systems", both, "L=Position lights", "RCtrl+L=Landing light", "RAlt+L=Taxi light", "B=Speed brake", "LShift+B=Speed brake out", "LCtrl+B=Speed brake in", "W=Wheel brakes", "LCtrl+E=Eject (three times)", "C=Canopy", "LCtrl+C=Canopy jettison", "O=Oxygen supply",
            "P=Drag chute", "N=Nose wheel steering", "R=Fuel dump", "LCtrl+R=Air refueling door", "Home=Engine start", "End=Engine stop", "LShift+Home=Jet fuel starter", "Oem102=Trim nose down", "Y=Autopilot altitude hold", "Z=Autopilot heading select", "LeftBracket=Course knob");
        Add("Defensive", all, "Q=Countermeasures dispense", "E=Countermeasures program", "LShift+Q=Chaff single", "LCtrl+Q=Flare single", "Insert=ECM on", "Delete=ECM standby", "V=Jammer mode");
        Add("Radio", both, "Backslash=Communication menu", "LAlt+Backslash=Push to talk UHF", "LCtrl+Backslash=Push to talk VHF", "Grave=Comms window");
        Add("Flight", sc, "X=Space brake", "U=Power toggle", "RShift=Boost", "NumPadPlus=Speed limiter up", "NumPadMinus=Speed limiter down", "LAlt+N=Landing system", "A=Strafe left", "D=Strafe right");
        Add("Mouse", all, "MOUSE_BTN3=Look around", "MOUSE_BTN4=Push to talk intercom", "MOUSE_WHEEL_UP=Zoom in a little", "MOUSE_WHEEL_DOWN=Zoom out a little", "LCtrl+MOUSE_BTN1=Designate target", "LCtrl+MOUSE_WHEEL_UP=Radar range up", "LCtrl+MOUSE_WHEEL_DOWN=Radar range down",
            "MOUSE_X=Head yaw", "MOUSE_Y=Head pitch");
        rows.RemoveAll(r => r.Name == "unused");
        // On a stick button and on a key.
        rows.First(r => r.Name == "Countermeasures dispense").Binds.Insert(0, (AxisTuningTests.Stick, "JOY_BTN14", []));
        rows.Add(new Row { Name = "Landing gear", Group = "Systems", Planes = both.Split(';'), Binds = [(AxisTuningTests.Stick, "JOY_BTN8", ["Shift A"])] });
        rows.Add(new Row { Name = "Flaps down", Group = "Systems", Planes = both.Split(';') });
        rows.Add(new Row { Name = "Pitch", Group = "Flight", Axis = true, Planes = all.Split(';'), Binds = [(AxisTuningTests.Stick, "JOY_Y", [])] });
        return rows;
    }

    public Task<EngineCommandResult> RunAsync(string engineExePath, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default)
    {
        string? output = Output(arguments);
        return output == null ? rest.RunAsync(engineExePath, arguments, cancellationToken)
            : Task.FromResult(new EngineCommandResult { ExitCode = 0, Duration = TimeSpan.FromMilliseconds(1), StandardOutput = output, StandardError = string.Empty, Arguments = arguments.ToArray() });
    }

    private static string Q(string text) => System.Text.Json.JsonSerializer.Serialize(text);

    private static string Reformer(string mod) => mod switch
    {
        "Shift A" => "Shift A§" + AxisTuningTests.Stick + "§JOY_BTN4§False",
        _ => mod.Contains('§') ? mod : mod + "§Keyboard§" + mod + "§False"
    };

    private string? Output(IReadOnlyList<string> args)
    {
        List<string> list = [.. args];
        int at = list.IndexOf("binds");
        if (AxisTuningTests.Seq(args, "relations", "list"))
            return "{\"Relations\":[" + string.Join(",", Rows.Select(r => "{\"Name\":" + Q(r.Name) + ",\"IsAxis\":" + (r.Axis ? "true" : "false") + ",\"Groups\":[" + Q(r.Group) + "],\"Titles\":[" + Q(r.Name + " (game)") + "],\"Nodes\":[" +
                string.Join(",", r.Planes.GroupBy(p => p.Split('|')[0]).Select(g => "{\"Id\":\"x\",\"Game\":" + Q(g.Key) + ",\"Aircraft\":{" + string.Join(",", g.Select(p => Q(p.Split('|')[1]) + ":true")) + "}}")) + "],\"Bind\":" +
                (r.Binds.Count == 0 ? "null" : "{\"Joystick\":" + Q(r.Binds[0].Device) + ",\"" + (r.Axis ? "JAxis" : "JButton") + "\":" + Q(r.Binds[0].Input) + "}") + "}")) + "]}";
        if (AxisTuningTests.Seq(args, "binds", "modifier", "list"))
            return string.Join(Environment.NewLine, Rows.SelectMany(r => r.Binds.SelectMany(b => b.Mods.Select(m => (Mod: m.Split('§')[0], r.Name)))).GroupBy(m => m.Mod).Select(g => "  - " + g.Key + " (" + g.Count() + "): " + string.Join(", ", g.Select(m => m.Name))).Prepend("Modifiers:"));
        if (AxisTuningTests.Seq(args, "binds", "list"))
            return "{\"Binds\":[" + string.Join(",", Rows.Where(r => r.Binds.Count > 0).Select(r => "{\"RelationName\":" + Q(r.Name) + "," + Bind(r, r.Binds[0]) +
                ",\"ExtraBinds\":[" + string.Join(",", r.Binds.Skip(1).Select((b, i) => "{\"Number\":" + (i + 2) + "," + Bind(r, b) + "}")) + "]}")) + "]}";
        if (at < 0 || at + 1 >= list.Count)
            return null;
        string[] change = [.. list.Skip(at).TakeWhile(a => a != "--profile")];
        List<string> mods = Enumerable.Range(0, change.Length - 1).Where(i => change[i] == "--modifier").Select(i => change[i + 1]).ToList();
        string Of(string option) => change[Array.IndexOf(change, option) + 1];
        switch (change[1])
        {
            case "set":
                Changes.Add(change);
                Row set = Rows.First(r => r.Name == change[2]);
                if (set.Binds.Count > 0)
                    set.Binds.RemoveAt(0);
                set.Binds.Insert(0, (Of("--device"), Of("--input"), [.. mods]));
                return "ok";
            case "clear":
                Changes.Add(change);
                Rows.First(r => r.Name == change[2]).Binds.RemoveAt(0);
                return "ok";
            case "extra":
                Changes.Add(change);
                Row extra = Rows.First(r => r.Name == change[3]);
                if (change[2] == "add")
                    extra.Binds.Add((Of("--device"), Of("--input"), mods.Count > 0 ? [.. mods] : extra.Binds[0].Mods));
                else if (change[2] == "remove")
                    extra.Binds.RemoveAt(int.Parse(change[4]) - 1);
                else if (change[2] == "set" && change.Contains("--clear-modifiers"))
                    extra.Binds[int.Parse(change[4]) - 1] = (extra.Binds[int.Parse(change[4]) - 1].Device, extra.Binds[int.Parse(change[4]) - 1].Input, []);
                return "ok";
            default:
                return null;
        }
    }

    private static string Bind(Row row, (string Device, string Input, string[] Mods) bind) =>
        "\"IsAxis\":" + (row.Axis ? "true" : "false") + ",\"Joystick\":" + Q(bind.Device) + ",\"JAxis\":" + Q(row.Axis ? bind.Input : string.Empty) + ",\"JButton\":" + Q(row.Axis ? string.Empty : bind.Input) +
        ",\"AllReformers\":[" + string.Join(",", bind.Mods.Select(m => Q(Reformer(m)))) + "]";

    // The window's view model with this profile.
    internal static async Task<(MainWindowViewModel Vm, KeyboardFakeEngine Engine)> LoadAsync(string work, IGameKeySource? games = null)
    {
        Directory.CreateDirectory(work);
        KeyboardFakeEngine engine = new(new LayoutRedesignRenderTests.LayoutFakeEngine(string.Empty, work));
        MainWindowViewModel vm = new(engine, new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = typeof(MainWindowViewModel).Assembly.Location };
        if (games != null)
            vm.GameKeySource = games;
        string profile = Path.Combine(work, "Keys.pr0file");
        File.WriteAllText(profile, "{}");
        vm.ProfilePath = profile;
        await vm.RefreshRelationsCommand.ExecuteAsync(null);
        await vm.RefreshBindsCommand.ExecuteAsync(null);
        await vm.RefreshModifiersCommand.ExecuteAsync(null);
        await vm.SuggestLayoutsCommand.ExecuteAsync(null);
        vm.StatusText = "Ready.";
        vm.CurrentStage = UiStage.Layout;
        return (vm, engine);
    }
}

// Stands in for the reading of the games' own keys: a part of the F-16's defaults in DCS.
internal sealed class FakeGameKeys : IGameKeySource
{
    public bool IsAvailable => true;

    public List<string> Asked { get; } = [];

    private static readonly (string Keys, string Title, string Relation)[] Defaults =
    [
        ("F1", "F1 Cockpit view", "Cockpit view"), ("F2", "F2 External view", "External view"), ("F4", "F4 Chase view", ""), ("F8", "F8 Target view", ""), ("F9", "F9 Ship view", ""), ("F12", "F12 Static object view", ""), ("Escape", "Mission menu", ""),
        ("Tab", "Lock target", ""), ("D5", "Next waypoint", ""), ("D6", "Longitudinal missile aiming", ""), ("D7", "Navigation page", ""), ("Pause", "Pause", ""), ("PrintScreen", "Screenshot", ""), ("CapsLock", "Radar mode", ""), ("G", "Landing gear", ""),
        ("Ctrl+E", "Eject (three times)", "Eject (three times)"), ("Shift+K", "Kneeboard current position mark", ""), ("K", "Kneeboard glance view", ""), ("LeftControl+T", "Trim reset", ""), ("Alt+J", "Jump into other aircraft", ""), ("PageUp", "Throttle up", ""),
        ("PageDown", "Throttle down", ""), ("UpArrow", "Nose down", ""), ("DownArrow", "Nose up", ""), ("LeftArrow", "Bank left", ""), ("RightArrow", "Bank right", ""), ("S", "Radar on", ""), ("NumberPad0", "Rudder center", ""), ("NumberPad1", "Zoom view", ""),
        ("V", "HUD declutter", ""), ("F", "Flaps", ""), ("MOUSE_BTN1", "Click in the cockpit", ""), ("MOUSE_BTN2", "Click in the cockpit, right", ""), ("MOUSE_BTN3", "Mouse look on", "")
    ];

    public Task<IReadOnlyList<SheetGameUse>> ReadAsync(IReadOnlyList<string> games, CancellationToken cancellation)
    {
        Asked.Add(string.Join(";", games));
        return Task.FromResult<IReadOnlyList<SheetGameUse>>(games.Any(g => g.StartsWith("DCS|", StringComparison.Ordinal))
            ? Defaults.Select(d => new SheetGameUse { Key = d.Keys.Split('+')[^1], Modifiers = [.. d.Keys.Split('+')[..^1]], Title = d.Title, Relation = d.Relation, Game = "DCS", Plane = "F-16C_50", Category = "General" }).ToList()
            : []);
    }
}
