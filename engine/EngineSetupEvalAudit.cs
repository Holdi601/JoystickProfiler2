using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using JoyPro.Setup;

namespace JoyPro.Engine
{
    // The per-target audit of engine setup eval (docs/auto-setup-eval.md#per-target-audit, docs/gamepad-layout.md):
    // --dcs-modules all|<ids> scores every DCS module of the function catalog on its own (its crew seats in its hangar)
    // instead of the 16 families, and audit.md / audit.json list every target against every setup class - gamepad
    // alone, gamepad + pedals / other devices, stick alone, cheap all-in-one HOTAS, stick + throttle, the run's random
    // setups and the regression set: rows, hard-gate passes, in-flight essentials, time-critical essentials unshifted
    // and the gates that fail. "Complete" is claimed only from this table (the owner caught a coverage claim without a
    // per-target audit before).
    internal static partial class EngineSetupEval
    {
        // Catalog planes that are no flying seat: camera / menu / voice layers, AI menus, door gunners, track-IR views,
        // aiming stations, the C-130J's load master and UI, the CH-47F's gun, the OH-58D copilot's rifle.
        private static readonly Regex NotFlyable = new Regex(@"AI_Menu|_Gunner$|TrackIR|AimingStation|LoadMaster|_UI$|_GUN$|Personal Weapon", RegexOptions.IgnoreCase);
        // Crew seats: scored in the hangar of their pilot seat (the module's owner has both), not on their own.
        private static readonly Regex CrewSeat = new Regex(@"_RIO$|_WSO$|_CPG$|_operator$| Copilot$| Gunner$", RegexOptions.IgnoreCase);

        // The DCS module targets: every flyable pilot seat of the function catalog (game flight mode variants included),
        // the module's crew seats in its hangar. wanted: null / "all" = every module, else these catalog names.
        internal static List<EvalTarget> ModuleTargets(List<string> wanted, List<string> warnings)
        {
            List<EvalTarget> targets = new List<EvalTarget>();
            List<string> errors = new List<string>();
            Dictionary<string, SetupFunction> functions;
            Dictionary<string, SetupAircraft> aircraft;
            List<SetupCommand> commands;
            if (!SetupCatalog.Load(EngineSetupWizard.FunctionsFolder(), errors, out functions, out aircraft, out commands))
            {
                warnings.AddRange(errors.Select(e => "--dcs-modules: " + e));
                return targets;
            }
            Dictionary<string, int> rows = commands.Where(c => string.Equals(c.Game, "DCS", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(c.Aircraft))
                                                   .GroupBy(c => c.Aircraft, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            Func<string, SetupAircraft> known = name => { SetupAircraft a; return aircraft.TryGetValue(name, out a) ? a : null; };
            List<string> planes = rows.Keys.Where(p =>
            {
                SetupAircraft a = known(p);
                if (a != null && !string.Equals(a.Game, "DCS", StringComparison.OrdinalIgnoreCase))
                    return false;
                if (a != null && a.Type != "fixed_wing" && a.Type != "rotary_wing")
                    return false;
                return !NotFlyable.IsMatch(p);
            }).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            List<string> pilots = planes.Where(p => !CrewSeat.IsMatch(p)).ToList();
            foreach (string pilot in pilots)
            {
                if (wanted != null && wanted.Count > 0 && !(wanted.Count == 1 && wanted[0].Equals("all", StringComparison.OrdinalIgnoreCase)) && !wanted.Contains(pilot, StringComparer.OrdinalIgnoreCase))
                    continue;
                SetupAircraft a = known(pilot);
                List<string> hangar = new List<string> { pilot };
                // (the seats of the same module, by name: F-14 + F-14_RIO, AH-64D_BLK_II_PLT + _CPG, OH-58D Pilot + Copilot, SA342 Pilot + Copilot / Gunner)
                string stem = Regex.Replace(pilot, @"(_PLT|_pilot| Pilot)$", string.Empty, RegexOptions.IgnoreCase);
                foreach (string seat in planes.Where(p => CrewSeat.IsMatch(p) && string.Equals(Regex.Replace(p, @"(_RIO|_WSO|_CPG|_operator| Copilot| Gunner)$", string.Empty, RegexOptions.IgnoreCase), stem, StringComparison.OrdinalIgnoreCase)))
                    hangar.Add(seat);
                EvalTarget target = new EvalTarget { Id = "DCS:" + pilot, Title = "DCS " + pilot + (hangar.Count > 1 ? " (+ " + string.Join(", ", hangar.Skip(1)) + ")" : string.Empty), Game = "DCS", Aircraft = pilot, Only = hangar };
                // (a module the aircraft list does not know yet: its class from the name, a helicopter by its rows' collective)
                if (a == null)
                    target.ClassOverride = commands.Any(c => string.Equals(c.Aircraft, pilot, StringComparison.OrdinalIgnoreCase) && c.Hotas == "collective") ? SetupClasses.Rotary : SetupClasses.Fixed;
                targets.Add(target);
            }
            return targets;
        }

        // The audit's setup classes, in table order.
        internal static readonly string[] AuditClasses = { "pad alone", "pad + pedals", "pad + others", "stick alone", "cheap HOTAS", "small + pedals", "stick + throttle", "grip alone", "random", "regression" };

        // Reported, not part of a target's pass: random and regression setups, and a stick grip without any throttle axis
        // (VKB Gladiator / Virpil Alpha alone) - most games' catalogs have no throttle step command for it.
        private static readonly HashSet<string> Informative = new HashSet<string>(StringComparer.Ordinal) { "grip alone", "random", "regression" };

        private static readonly HashSet<string> CheapHotas = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "tflight-hotas4", "ac8-tflight" };

        internal static string AuditClass(EvalResult result, EvalSetup setup)
        {
            List<string> roles = result.Roles.ContainsKey(setup.Id) ? result.Roles[setup.Id] : new List<string>();
            if (setup.Kind.StartsWith("gamepad", StringComparison.Ordinal) || setup.Id == "gamepad-only")
            {
                if (setup.Devices.Count == 1)
                    return "pad alone";
                return roles.Any(r => r.Contains("= pedals")) ? "pad + pedals" : "pad + others";
            }
            if (setup.Kind == "random")
                return "random";
            if (setup.Kind == "regression")
                return "regression";
            if (setup.Id == "stick-only")
                return "stick alone";
            if (setup.Kind == "small")
                return setup.Devices.Count > 1 ? "small + pedals" : Regex.IsMatch(setup.Id, "^(vkb-nxt|virpil-alpha)-only$") ? "grip alone" :
                       roles.Any(r => r.Contains("= throttle")) || Regex.IsMatch(setup.Id, "hotas|x52|x45") ? "cheap HOTAS" : "stick alone";
            if (CheapHotas.Contains(setup.Id))
                return "cheap HOTAS";
            return "stick + throttle";
        }

        internal sealed class AuditCell
        {
            public string Class = string.Empty;
            public int Rows;
            public int HardPass;
            public double Essentials;
            public int CriticalComplete;
            public List<string> Failing = new List<string>();   // "setup: gate (detail)"
        }

        internal sealed class AuditTarget
        {
            public string Target = string.Empty;
            public string Game = string.Empty;
            public string Class = string.Empty;
            public List<AuditCell> Cells = new List<AuditCell>();
            // every fixed setup class passes its hard gates (random / regression rows are listed, judged by the run's thresholds)
            public bool Pass { get { return Cells.Where(c => !Informative.Contains(c.Class)).All(c => c.HardPass == c.Rows); } }
        }

        internal static List<AuditTarget> Audit(EvalResult result)
        {
            List<AuditTarget> list = new List<AuditTarget>();
            List<Tuple<EvalResult, EvalRow>> rows = result.Rows.Where(r => r.Stage == "setup").Select(r => Tuple.Create(result, r))
                .Concat((result.Gamepad == null ? new List<EvalRow>() : result.Gamepad.Rows).Select(r => Tuple.Create(result.Gamepad, r))).ToList();
            foreach (EvalTarget target in result.Targets.Where(t => !t.Pad))
            {
                AuditTarget audit = new AuditTarget { Target = target.Id, Game = target.Game };
                List<Tuple<EvalResult, EvalRow>> mine = rows.Where(x => string.Equals(x.Item2.Target, target.Id, StringComparison.OrdinalIgnoreCase)).ToList();
                audit.Class = mine.Select(x => x.Item2.EssentialClass).FirstOrDefault(c => !string.IsNullOrEmpty(c)) ?? string.Empty;
                foreach (string cls in AuditClasses)
                {
                    List<Tuple<EvalResult, EvalRow>> cellRows = mine.Where(x =>
                    {
                        EvalSetup setup = x.Item1.Setups.FirstOrDefault(s => s.Id == x.Item2.Setup);
                        return setup != null && AuditClass(x.Item1, setup) == cls;
                    }).ToList();
                    if (cellRows.Count == 0)
                        continue;
                    AuditCell cell = new AuditCell
                    {
                        Class = cls,
                        Rows = cellRows.Count,
                        HardPass = cellRows.Count(x => x.Item2.HardPass),
                        Essentials = Mean(cellRows.Where(x => x.Item2.Essentials.Count > 0).Select(x => EssentialPct(x.Item2))),
                        CriticalComplete = cellRows.Count(x => CriticalComplete(x.Item2))
                    };
                    foreach (Tuple<EvalResult, EvalRow> x in cellRows.Where(x => !x.Item2.HardPass))
                        cell.Failing.Add(x.Item2.Setup + ": " + (x.Item2.Error.Length > 0 ? x.Item2.Error :
                            string.Join("; ", x.Item2.Gates.Where(g => g.Status == "fail").Select(g => g.Gate + " (" + g.Detail + ")")
                                                          .Concat(x.Item2.Destructive.Select(d => "destructive (" + d + ")")))));
                    audit.Cells.Add(cell);
                }
                list.Add(audit);
            }
            return list;
        }

        internal static List<string> AuditFailures(List<AuditTarget> audit)
        {
            return audit.Where(a => !a.Pass).Select(a => "audit " + a.Target + ": " + string.Join("; ", a.Cells.Where(c => !Informative.Contains(c.Class) && c.HardPass < c.Rows)
                                                                                                          .SelectMany(c => c.Failing.Take(2).Select(f => c.Class + " " + f)))).ToList();
        }

        internal static string AuditMarkdown(EvalResult result, List<AuditTarget> audit, string commandLine)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Setup eval: per-target audit");
            sb.AppendLine();
            sb.AppendLine("Every target against every setup class, setup alone. Seed " + result.Seed.ToString(CultureInfo.InvariantCulture) + " (repeat with --seed " +
                          result.Seed.ToString(CultureInfo.InvariantCulture) + "). Command: `engine " + commandLine + "`.");
            sb.AppendLine();
            sb.AppendLine("Cell = hard-gate passes / rows, then in-flight essentials reached % and rows with every time-critical essential unshifted. " +
                          "A target passes when every row of the fixed classes passes its hard gates (random and regression rows are listed below).");
            sb.AppendLine();
            sb.AppendLine("## Setups");
            sb.AppendLine();
            sb.AppendLine("| Class | Setup | Devices |");
            sb.AppendLine("|---|---|---|");
            foreach (EvalResult part in new[] { result, result.Gamepad }.Where(p => p != null))
                foreach (EvalSetup setup in part.Setups)
                    sb.AppendLine("| " + AuditClass(part, setup) + " | " + setup.Id + " | " + Cell(string.Join(" + ", setup.Devices.Select(d => d.Catalog))) + " |");
            sb.AppendLine();
            List<string> classes = AuditClasses.Where(c => audit.Any(a => a.Cells.Any(x => x.Class == c))).ToList();
            sb.AppendLine("## Summary per game");
            sb.AppendLine();
            sb.AppendLine("| Game | Targets | Targets passing | " + string.Join(" | ", classes) + " |");
            sb.AppendLine("|---|---|---|" + string.Concat(classes.Select(c => "---|")));
            Func<IEnumerable<AuditCell>, string> sum = cells =>
            {
                List<AuditCell> l = cells.ToList();
                if (l.Count == 0)
                    return "-";
                int n = l.Sum(c => c.Rows);
                return l.Sum(c => c.HardPass).ToString(CultureInfo.InvariantCulture) + "/" + n.ToString(CultureInfo.InvariantCulture) + ", ess " +
                       Pct(l.Sum(c => c.Essentials * c.Rows) / Math.Max(1, n)) + ", tc " + Pct(100.0 * l.Sum(c => c.CriticalComplete) / Math.Max(1, n));
            };
            foreach (IGrouping<string, AuditTarget> game in audit.GroupBy(a => a.Game, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                sb.AppendLine("| " + game.Key + " | " + game.Count().ToString(CultureInfo.InvariantCulture) + " | " + game.Count(a => a.Pass).ToString(CultureInfo.InvariantCulture) + " | " +
                              string.Join(" | ", classes.Select(c => sum(game.SelectMany(a => a.Cells.Where(x => x.Class == c))))) + " |");
            sb.AppendLine("| **all** | " + audit.Count.ToString(CultureInfo.InvariantCulture) + " | " + audit.Count(a => a.Pass).ToString(CultureInfo.InvariantCulture) + " | " +
                          string.Join(" | ", classes.Select(c => sum(audit.SelectMany(a => a.Cells.Where(x => x.Class == c))))) + " |");
            sb.AppendLine();
            sb.AppendLine("## Per target");
            sb.AppendLine();
            sb.AppendLine("| Target | Class | Pass | " + string.Join(" | ", classes) + " |");
            sb.AppendLine("|---|---|---|" + string.Concat(classes.Select(c => "---|")));
            foreach (AuditTarget a in audit)
                sb.AppendLine("| " + a.Target + " | " + a.Class + " | " + (a.Pass ? "yes" : "**no**") + " | " + string.Join(" | ", classes.Select(c => sum(a.Cells.Where(x => x.Class == c)))) + " |");
            sb.AppendLine();
            sb.AppendLine("## Failing rows");
            sb.AppendLine();
            int failing = 0;
            foreach (AuditTarget a in audit)
                foreach (AuditCell c in a.Cells)
                    foreach (string f in c.Failing)
                    {
                        sb.AppendLine("- " + a.Target + " | " + c.Class + " | " + f);
                        failing++;
                    }
            if (failing == 0)
                sb.AppendLine("None.");
            sb.AppendLine();
            sb.AppendLine("## Essentials missed (all rows)");
            sb.AppendLine();
            List<EvalRow> all = result.Rows.Where(r => r.Stage == "setup").Concat(result.Gamepad == null ? new List<EvalRow>() : result.Gamepad.Rows).ToList();
            foreach (var miss in all.SelectMany(r => r.Essentials.Where(e => e.Status == "fail").Select(e => r.EssentialClass + " " + e.Id + (e.Critical ? " (time-critical)" : string.Empty)))
                         .GroupBy(x => x).OrderByDescending(g => g.Count()).Take(20))
                sb.AppendLine("- " + miss.Key + ": " + miss.Count().ToString(CultureInfo.InvariantCulture) + " rows");
            sb.AppendLine();
            return sb.ToString();
        }

        internal static object AuditJson(EvalResult result, List<AuditTarget> audit)
        {
            return new Dictionary<string, object>
            {
                { "Seed", result.Seed },
                { "Date", result.Date },
                { "Targets", audit.Select(a => (object)new Dictionary<string, object>
                    {
                        { "Target", a.Target }, { "Game", a.Game }, { "Class", a.Class }, { "Pass", a.Pass },
                        { "Cells", a.Cells.Select(c => (object)new Dictionary<string, object>
                            {
                                { "Class", c.Class }, { "Rows", c.Rows }, { "HardPass", c.HardPass }, { "Essentials", Math.Round(c.Essentials, 1) },
                                { "CriticalComplete", c.CriticalComplete }, { "Failing", c.Failing.Cast<object>().ToList() }
                            }).ToList() }
                    }).ToList() }
            };
        }
    }
}
