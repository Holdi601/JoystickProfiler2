using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using JoyPro.DeviceReference;

namespace JoyPro.Engine
{
    // The gamepad stage of engine setup eval (docs/gamepad-layout.md, docs/auto-setup-eval.md#gamepad): a physical
    // gamepad (Xbox / DualSense / DualShock 4) as the flying device, alone and with pedals, a button box or panels, against
    // every target of the run. Fixed setups, fresh random gamepad setups from the run's seed and a tracked regression
    // set (engine/tests/fixtures/setup-eval-gamepad-regression.tsv). Rows are kept apart from the main rows (their counts
    // and thresholds stay as they are) and reported per game: pad alone and pad + other devices.
    internal static partial class EngineSetupEval
    {
        internal static List<EvalSetup> GamepadSetups()
        {
            List<EvalSetup> list = new List<EvalSetup>
            {
                S("pad-xbox", "Xbox controller alone", "microsoft-xbox-controller"),
                S("pad-dualsense", "DualSense alone", "sony-dualsense"),
                S("pad-dualshock4", "DualShock 4 alone", "sony-dualshock-4"),
                S("pad-xbox-pedals", "Xbox controller + Thrustmaster TFRP pedals", "microsoft-xbox-controller", "thrustmaster-tfrp"),
                S("pad-xbox-bbi32", "Xbox controller + Leo Bodnar BBI-32 button box", "microsoft-xbox-controller", "leobodnar-bbi32")
            };
            foreach (EvalSetup setup in list)
            {
                setup.Kind = "gamepad";
                setup.Shape = setup.Devices.Count == 1 ? "pad alone" : "pad + others";
            }
            return list;
        }

        // Random gamepad setups: one catalog gamepad, then none, one or two of pedals / panels / button boxes. Seeded.
        internal static List<EvalSetup> RandomGamepadSetups(int count, int seed, List<string> warnings)
        {
            List<KbDevice> kb = EngineDeviceKb.Load(warnings).Where(d => d.Id.Length > 0 && !d.Incomplete).OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
            List<KbDevice> pads = kb.Where(d => d.Kind == "gamepad" && (d.Axes.Count + d.Controls.Count) > 0).ToList();
            List<KbDevice> pedals = kb.Where(d => d.Kind == "pedals" && d.Axes.Count > 0).ToList();
            List<KbDevice> panels = kb.Where(d => (d.Kind == "panel" || d.Kind == "mfd" || d.Kind == "controller") && d.Controls.Count >= 4).ToList();
            List<EvalSetup> list = new List<EvalSetup>();
            if (pads.Count == 0)
                return list;
            // (another stream than RandomSetups: the same seed must not draw the same numbers for both)
            Random rng = new Random(unchecked(seed * 31 + 17));
            for (int i = 0; i < count; i++)
            {
                List<KbDevice> chosen = new List<KbDevice> { pads[rng.Next(pads.Count)] };
                int extras = rng.Next(3);
                for (int e = 0; e < extras; e++)
                {
                    List<KbDevice> from = rng.NextDouble() < 0.5 && pedals.Count > 0 ? pedals : panels;
                    if (from.Count > 0)
                        chosen.Add(from[rng.Next(from.Count)]);
                }
                chosen = chosen.GroupBy(d => d.Id, StringComparer.Ordinal).Select(g => g.First()).ToList();
                // (one pedal set at most: two would fight over the rudder)
                if (chosen.Count(d => d.Kind == "pedals") > 1)
                    chosen.Remove(chosen.Last(d => d.Kind == "pedals"));
                EvalSetup setup = new EvalSetup { Id = "pad-random-" + (i + 1).ToString("D2", CultureInfo.InvariantCulture), Kind = "gamepad-random", Seed = seed, Shape = chosen.Count == 1 ? "pad alone" : "pad + others" };
                foreach (KbDevice device in chosen)
                    setup.Devices.Add(new EvalDevice { Catalog = device.Id });
                setup.Name = setup.Shape + ": " + string.Join(" + ", chosen.Select(d => d.Name));
                list.Add(setup);
            }
            return list;
        }

        internal static string FindGamepadRegressionFile()
        {
            string main = FindRegressionFile();
            if (main == null)
                return null;
            string file = Path.Combine(Path.GetDirectoryName(main), "setup-eval-gamepad-regression.tsv");
            return File.Exists(file) ? file : null;
        }

        internal static List<EvalSetup> LoadGamepadRegression(string file, List<string> warnings)
        {
            List<EvalSetup> list = LoadRegression(file, warnings);
            foreach (EvalSetup setup in list)
            {
                setup.Kind = "gamepad-regression";
                if (setup.Shape.Length == 0)
                    setup.Shape = setup.Devices.Count == 1 ? "pad alone" : "pad + others";
            }
            return list;
        }

        // The stage: the setup-alone rows only (no typical hangar, no AC8 pad, no fill, no pipeline).
        internal static EvalResult RunGamepad(List<EvalSetup> setups, List<EvalTarget> targets, string workFolder, int seed, Action<string> progress)
        {
            bool typical = Typical, padAlone = PadAlone, fill = FillGaps;
            Typical = false;
            PadAlone = false;
            FillGaps = false;
            try
            {
                return Run(setups, targets.Where(t => !t.Pad).ToList(), Path.Combine(workFolder, "gamepad-devices"), seed, progress, false);
            }
            finally
            {
                Typical = typical;
                PadAlone = padAlone;
                FillGaps = fill;
            }
        }

        private static bool PadAloneRow(EvalResult gamepad, EvalRow row)
        {
            EvalSetup setup = gamepad.Setups.FirstOrDefault(s => s.Id == row.Setup);
            return setup != null && setup.Devices.Count == 1;
        }

        internal static List<string> GamepadFailures(EvalResult gamepad, double minHard)
        {
            List<string> failures = new List<string>();
            if (gamepad == null)
                return failures;
            foreach (EvalRow row in gamepad.Rows.Where(r => r.Error.Length > 0))
                failures.Add("gamepad " + Who(gamepad, row.Setup) + " x " + row.Target + ": " + row.Error);
            if (minHard > 0 && gamepad.Rows.Count > 0 && HardPassRate(gamepad.Rows) < minHard)
                failures.Add("gamepad setups: hard gates passed in " + Pct(HardPassRate(gamepad.Rows)) + " % of the rows < " + Pct(minHard) + " % (" +
                             string.Join("; ", gamepad.Rows.Where(r => !r.HardPass).Take(5).Select(r => r.Setup + " x " + r.Target + ": " +
                                 string.Join(", ", r.Gates.Where(g => g.Status == "fail").Select(g => g.Gate)) + (r.Destructive.Count > 0 ? " destructive" : string.Empty))) + ")");
            return failures;
        }

        internal static string GamepadSummary(EvalResult gamepad)
        {
            Func<IEnumerable<EvalRow>, string> part = rows =>
            {
                List<EvalRow> list = rows.ToList();
                return list.Count == 0 ? "no rows" : "hard gates " + Pct(HardPassRate(list)) + " %, coverage " + Pct(WMean(list, r => r.Coverage)) + " %, " + EssentialsSummary(list);
            };
            return "pad alone " + part(gamepad.Rows.Where(r => PadAloneRow(gamepad, r))) + "; pad + other devices " + part(gamepad.Rows.Where(r => !PadAloneRow(gamepad, r)));
        }

        // The per-game audit table (pad alone / pad + other devices) and the failing rows.
        internal static string GamepadMarkdown(EvalResult gamepad, List<string> failures)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Setup eval: gamepad as the flying device");
            sb.AppendLine();
            sb.AppendLine("The controller layout (docs/gamepad-layout.md) on every target, setup alone. Seed " + gamepad.Seed.ToString(CultureInfo.InvariantCulture) +
                          " (the random gamepad setups; repeat with --seed " + gamepad.Seed.ToString(CultureInfo.InvariantCulture) + ")" +
                          (gamepad.RegressionFile.Length > 0 ? ", regression set " + gamepad.RegressionFile : string.Empty) + ".");
            sb.AppendLine();
            sb.AppendLine(failures.Count == 0 ? "Thresholds: all passed." : "Failed: " + string.Join("; ", failures));
            sb.AppendLine();
            sb.AppendLine("## Setups");
            sb.AppendLine();
            sb.AppendLine("| Setup | Kind | Shape | Devices | Roles |");
            sb.AppendLine("|---|---|---|---|---|");
            foreach (EvalSetup setup in gamepad.Setups)
                sb.AppendLine("| " + setup.Id + " | " + setup.Kind + " | " + setup.Shape + " | " + Cell(string.Join(", ", setup.Devices.Select(d => d.Catalog))) + " | " +
                              Cell(string.Join("; ", gamepad.Roles.ContainsKey(setup.Id) ? gamepad.Roles[setup.Id] : new List<string>())) + " |");
            sb.AppendLine();
            sb.AppendLine("## Per game");
            sb.AppendLine();
            sb.AppendLine("Hard gates = rows that pass every hard gate; essentials = the in-flight essentials of the class reached (docs/auto-setup-eval.md#in-flight-essentials).");
            sb.AppendLine();
            sb.AppendLine("| Game | Targets | Pad alone: rows | hard pass % | coverage % | essentials % | Pad + others: rows | hard pass % | coverage % | essentials % | Failing gates |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
            Dictionary<string, EvalTarget> byId = gamepad.Targets.ToDictionary(t => t.Id, t => t, StringComparer.OrdinalIgnoreCase);
            Func<EvalRow, string> gameOf = r => byId.ContainsKey(r.Target) ? byId[r.Target].Game : r.Target;
            Func<List<EvalRow>, string> cells = list =>
            {
                if (list.Count == 0)
                    return "0 | - | - | -";
                List<EvalRow> withEssentials = list.Where(r => r.Essentials.Count > 0).ToList();
                return list.Count.ToString(CultureInfo.InvariantCulture) + " | " + Pct(HardPassRate(list)) + " | " + Pct(Mean(list.Select(r => r.Coverage))) + " | " +
                       (withEssentials.Count == 0 ? "-" : Pct(Mean(withEssentials.Select(EssentialPct))));
            };
            foreach (IGrouping<string, EvalRow> game in gamepad.Rows.GroupBy(gameOf, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                List<EvalRow> alone = game.Where(r => PadAloneRow(gamepad, r)).ToList();
                List<EvalRow> others = game.Where(r => !PadAloneRow(gamepad, r)).ToList();
                string failing = string.Join(", ", game.SelectMany(r => r.Gates.Where(g => g.Status == "fail").Select(g => g.Gate)).Concat(game.Where(r => r.Destructive.Count > 0).Select(r => "destructive"))
                                                       .GroupBy(g => g, StringComparer.Ordinal).Select(g => g.Key + (g.Count() > 1 ? " x" + g.Count().ToString(CultureInfo.InvariantCulture) : string.Empty)));
                sb.AppendLine("| " + game.Key + " | " + game.Select(r => r.Target).Distinct(StringComparer.OrdinalIgnoreCase).Count().ToString(CultureInfo.InvariantCulture) + " | " +
                              cells(alone) + " | " + cells(others) + " | " + Cell(failing.Length == 0 ? "-" : failing) + " |");
            }
            List<EvalRow> all = gamepad.Rows;
            sb.AppendLine("| **all** | " + gamepad.Targets.Count.ToString(CultureInfo.InvariantCulture) + " | " + cells(all.Where(r => PadAloneRow(gamepad, r)).ToList()) + " | " +
                          cells(all.Where(r => !PadAloneRow(gamepad, r)).ToList()) + " | |");
            sb.AppendLine();
            List<EvalRow> failingRows = all.Where(r => !r.HardPass).ToList();
            sb.AppendLine("## Rows that fail a hard gate");
            sb.AppendLine();
            if (failingRows.Count == 0)
                sb.AppendLine("None.");
            foreach (EvalRow row in failingRows)
                sb.AppendLine("- " + Who(gamepad, row.Setup) + " x " + row.Target + ": " + (row.Error.Length > 0 ? row.Error : string.Join("; ", row.Gates.Where(g => g.Status == "fail").Select(g => g.Gate + " (" + g.Detail + ")")) +
                              (row.Destructive.Count > 0 ? "; destructive: " + string.Join(", ", row.Destructive) : string.Empty)));
            sb.AppendLine();
            if (gamepad.NotApplicable.Count > 0)
            {
                sb.AppendLine("## Not applicable");
                sb.AppendLine();
                foreach (string line in gamepad.NotApplicable)
                    sb.AppendLine("- " + line);
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
