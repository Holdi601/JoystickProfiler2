using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using JoyPro.History;

namespace JoyPro.Engine
{
    // Automatic expand (docs/relation-builder.md#auto-expand, opt-in: "Automatically expand new aircraft and new
    // commands"): when a game gains an aircraft, vehicle or module, or an aircraft of the profile gains commands (a game
    // update, a command list read again), JoyPro runs the Expand plan for it (EngineRelationExpand, the same code as the
    // window), applies the lines it is sure of in one history version and leaves the rest open for review.
    //   What JoyPro knew last time: <data>\AutoExpand\<profile id>.json (per profile): the installed targets ("DCS|F-16C_50",
    //   "FalconBMS|FalconBMS") and the command ids of the targets the profile has binds for. Nothing else is kept.
    //   - relations expand targets --known <file>   the Start page's look at the games: also says what is new against the
    //     file; when nothing is new the file follows the games (written only when it changed), a missing file is the
    //     baseline (nothing is new on the first look).
    //   - relations expand auto [--known <file>] [--llm off|auto|on] [--grip ...] [--dry-run]   plans and applies what is
    //     new: a new target (installed, nothing of it in the profile) and the new commands of a target in the profile.
    //     Applied: ticked lines of high confidence without a conflict. Open (a review plan file per target, the Expand
    //     window reads it): the rest and the important functions without a free input.
    //   - relations expand auto --baseline   the file as the games are now (the option was switched on).
    // The game folders are never written here: the export stays the user's (the notice offers it).
    internal static class EngineAutoExpand
    {
        public const string FolderName = "AutoExpand";

        public static string Folder()
        {
            return Path.Combine(global::JoyPro.Logging.JoyProDataFolder.Root(), FolderName);
        }

        // The file of what JoyPro knew last time, per profile (the history's profile id: name + hash of the path).
        public static string KnownFile(string profilePath)
        {
            return Path.Combine(Folder(), ProfileHistory.IdFor(profilePath) + ".json");
        }

        private static string ReviewFile(string knownFile, string target)
        {
            StringBuilder safe = new StringBuilder();
            foreach (char c in target)
                safe.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            string stem = Path.GetFileNameWithoutExtension(knownFile);
            return Path.Combine(Path.GetDirectoryName(knownFile) ?? Folder(), stem + "-" + safe + ".plan.json");
        }

        // ------------------------------------------------------------------------------------------------------
        // What is known now and what is new
        // ------------------------------------------------------------------------------------------------------

        // "GAME|plane" (non-DCS: "GAME|GAME") -> the command ids of the game lists (not the ones only found in the user's
        // own files: they come and go with his files).
        private static Dictionary<string, HashSet<string>> CommandIds(List<string> warnings)
        {
            Dictionary<string, HashSet<string>> ids = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (EngineRelationSuggest.Command command in EngineRelationSuggest.Index(warnings).Where(c => c != null && !string.IsNullOrEmpty(c.Id) && !c.FromYourFiles && !Games.GameRegistry.IsCompanion(c.Game)))
            {
                string game = EngineAutoGroup.IsDcs(command.Game) ? "DCS" : command.Game;
                string key = game == "DCS" ? "DCS|" + command.Plane : game + "|" + game;
                HashSet<string> set;
                if (!ids.TryGetValue(key, out set))
                    ids[key] = set = new HashSet<string>(StringComparer.Ordinal);
                set.Add(command.Id);
            }
            return ids;
        }

        private static string KeyOf(EngineExpandTarget target)
        {
            return target.Game + "|" + target.Key;
        }

        // The file as the games are now: every installed target, and the ids of every target the profile has (plus the
        // ones given, e.g. the targets just expanded).
        private static EngineAutoExpandKnown Now(EngineExpandTargets targets, Dictionary<string, HashSet<string>> ids, IEnumerable<string> alsoIds)
        {
            EngineAutoExpandKnown known = new EngineAutoExpandKnown();
            known.Installed.AddRange(targets.Targets.Where(t => t.Installed).Select(KeyOf).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase));
            HashSet<string> withIds = new HashSet<string>(targets.Targets.Where(t => t.ProfileActions > 0).Select(KeyOf), StringComparer.OrdinalIgnoreCase);
            foreach (string key in alsoIds ?? Enumerable.Empty<string>())
                withIds.Add(key);
            foreach (string key in withIds.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                HashSet<string> set;
                if (ids.TryGetValue(key, out set) && set.Count > 0)
                    known.Targets.Add(new EngineAutoExpandKnownTarget { Target = key, Ids = set.OrderBy(i => i, StringComparer.Ordinal).ToList() });
            }
            return known;
        }

        private static List<EngineAutoExpandChange> Diff(EngineExpandTargets targets, Dictionary<string, HashSet<string>> ids, EngineAutoExpandKnown known)
        {
            List<EngineAutoExpandChange> changes = new List<EngineAutoExpandChange>();
            HashSet<string> installedBefore = new HashSet<string>(known.Installed ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<string>> idsBefore = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (EngineAutoExpandKnownTarget target in known.Targets ?? new List<EngineAutoExpandKnownTarget>())
            {
                if (target != null && !string.IsNullOrEmpty(target.Target))
                    idsBefore[target.Target] = new HashSet<string>(target.Ids ?? new List<string>(), StringComparer.Ordinal);
            }
            // Modules the profile had at the last look (any seat of them).
            HashSet<string> modulesBefore = new HashSet<string>(targets.Targets.Where(t => idsBefore.ContainsKey(KeyOf(t))).Select(t => t.Game + "|" + t.Module), StringComparer.OrdinalIgnoreCase);
            foreach (EngineExpandTarget target in targets.Targets)
            {
                string key = KeyOf(target);
                HashSet<string> now;
                ids.TryGetValue(key, out now);
                // A new aircraft, vehicle, module or game: installed since the last look, nothing of it in the profile (the
                // Start page's rule: a module whose other seat is flown is no new module; second seats and pseudo seats go
                // with their module). The profile load switches a new aircraft on in the relations whose commands it shares
                // ("Updated to the new command lists"): then it has actions but was not in the profile at the last look,
                // so it is still new here (the plan fills the rest; relations that already tick it are skipped).
                bool switchedOnByLoad = target.Installed && target.ProfileActions > 0 && !idsBefore.ContainsKey(key) &&
                                        !modulesBefore.Contains(target.Game + "|" + target.Module);
                if ((target.New || switchedOnByLoad) && !target.Seat && !target.PseudoSeat && !installedBefore.Contains(key))
                {
                    changes.Add(new EngineAutoExpandChange { Target = key, Title = target.Name, Kind = "new-target", Count = now == null ? 0 : now.Count });
                    continue;
                }
                // New commands of a target the profile has (known before: a target without ids in the file is recorded
                // first, never compared with nothing).
                HashSet<string> before;
                if (target.ProfileActions > 0 && now != null && idsBefore.TryGetValue(key, out before))
                {
                    List<string> fresh = now.Where(i => !before.Contains(i)).OrderBy(i => i, StringComparer.Ordinal).ToList();
                    if (fresh.Count > 0)
                        changes.Add(new EngineAutoExpandChange { Target = key, Title = target.Name, Kind = "new-commands", Count = fresh.Count, Ids = fresh });
                }
            }
            return changes;
        }

        private static EngineAutoExpandKnown ReadKnown(string file, List<string> warnings)
        {
            if (!File.Exists(file))
                return null;
            try
            {
                EngineAutoExpandKnown known = EngineSerialization.FromJson<EngineAutoExpandKnown>(File.ReadAllText(file, Encoding.UTF8));
                if (known != null)
                {
                    known.Installed = known.Installed ?? new List<string>();
                    known.Targets = known.Targets ?? new List<EngineAutoExpandKnownTarget>();
                }
                return known;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is IOException || ex is UnauthorizedAccessException)
            {
                // A damaged file is a new baseline (nothing is applied from a guess).
                warnings.Add("Automatic expand: what JoyPro knew could not be read (" + WriteProblems.Text(ex) + "); it starts again from the games as they are now.");
                return null;
            }
        }

        // Written only when it changed (the Start page's look at the games writes nothing on an ordinary start).
        private static void WriteKnown(string file, EngineAutoExpandKnown known)
        {
            string json = EngineSerialization.ToJson(known);
            try
            {
                if (File.Exists(file) && string.Equals(File.ReadAllText(file, Encoding.UTF8), json, StringComparison.Ordinal))
                    return;
            }
            catch (IOException)
            {
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file) ?? Folder());
            ProfileHistory.WriteFileAtomic(file, new UTF8Encoding(false).GetBytes(json), false);
        }

        // relations expand targets --known <file>: what is new (nothing is applied here). Nothing new: the file follows
        // the games; a missing file: the baseline.
        public static EngineAutoExpandCheck Check(EngineExpandTargets targets, string knownFile, List<string> warnings)
        {
            EngineAutoExpandCheck check = new EngineAutoExpandCheck { Known = knownFile };
            Dictionary<string, HashSet<string>> ids = CommandIds(warnings);
            EngineAutoExpandKnown known = ReadKnown(knownFile, warnings);
            if (known == null)
            {
                WriteKnown(knownFile, Now(targets, ids, null));
                check.Baseline = true;
                return check;
            }
            check.Changes.AddRange(Diff(targets, ids, known));
            if (check.Changes.Count == 0)
                WriteKnown(knownFile, Now(targets, ids, null));
            return check;
        }

        // ------------------------------------------------------------------------------------------------------
        // Plan and apply what is new
        // ------------------------------------------------------------------------------------------------------

        // A line JoyPro applies without asking: ticked, sure (the catalog, a relation of that name or the planner's new
        // relation), no input conflict. Everything else stays open for review.
        internal static bool Confident(EngineExpandLine line)
        {
            return line.Kind != "unplaced" && line.Selected && string.Equals(line.Confidence, "high", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(line.Conflict);
        }

        public static EngineAutoExpandResult Run(string knownFile, bool baseline, bool dryRun, EngineRelationExpand.Options template, List<string> warnings)
        {
            EngineAutoExpandResult result = new EngineAutoExpandResult { Known = knownFile, DryRun = dryRun };
            EngineExpandTargets targets = EngineRelationExpand.Targets(warnings);
            Dictionary<string, HashSet<string>> ids = CommandIds(warnings);
            EngineAutoExpandKnown known = baseline ? null : ReadKnown(knownFile, warnings);
            if (known == null)
            {
                result.Baseline = true;
                if (!dryRun)
                    WriteKnown(knownFile, Now(targets, ids, null));
                result.Note = "Automatic expand: what JoyPro knows now is the start; new aircraft and new commands from now on are expanded.";
                return result;
            }
            result.Changes.AddRange(Diff(targets, ids, known));
            List<string> expanded = new List<string>();
            int step = 0;
            foreach (EngineAutoExpandChange change in result.Changes)
            {
                EngineProgress.Step(step++, result.Changes.Count, "Expanding automatically", change.Title);
                EngineAutoExpandOutcome outcome = Expand(change, template, knownFile, dryRun, warnings);
                result.Targets.Add(outcome);
                expanded.Add(change.Target);
                if (outcome.Placed > 0)
                    result.Changed = true;
            }
            result.Games.AddRange(result.Targets.Where(t => t.Placed > 0).Select(t => t.Game).Distinct(StringComparer.OrdinalIgnoreCase));
            if (!dryRun)
                WriteKnown(knownFile, Now(targets, ids, expanded));
            result.Note = result.Targets.Count == 0
                ? "Automatic expand: nothing new."
                : "Automatic expand: " + string.Join(", ", result.Targets.Select(t => t.Title + " (" + t.Placed.ToString(CultureInfo.InvariantCulture) + " placed, " + t.ToCheck.ToString(CultureInfo.InvariantCulture) + " to check)"));
            return result;
        }

        private static EngineAutoExpandOutcome Expand(EngineAutoExpandChange change, EngineRelationExpand.Options template, string knownFile, bool dryRun, List<string> warnings)
        {
            string game = EngineRelationFill.GameOf(change.Target), plane = EngineRelationFill.PlaneOf(change.Target);
            EngineAutoExpandOutcome outcome = new EngineAutoExpandOutcome
            {
                Target = change.Target, Title = change.Title, Kind = change.Kind, Game = game, Plane = plane, NewCommands = change.Count
            };
            EngineRelationExpand.Options options = new EngineRelationExpand.Options
            {
                Llm = template.Llm, Modifiers = template.Modifiers, Placement = template.Placement, Choices = template.Choices
            };
            options.Targets.Add(game == "DCS" ? "DCS:" + plane : game);
            EngineExpandPlan plan = EngineRelationExpand.Plan(options, warnings);
            if (plan.Targets.Count == 0)
            {
                outcome.Problems.Add(plan.Summary);
                return outcome;
            }
            // New commands of a target the profile has: only the lines of those commands (the rest of the aircraft was
            // left as it is on purpose).
            if (change.Kind == "new-commands")
                KeepOnly(plan, new HashSet<string>(change.Ids, StringComparer.Ordinal));
            outcome.Title = plan.TargetTitles.FirstOrDefault() ?? change.Title;

            HashSet<string> applied = new HashSet<string>(plan.Lines.Where(Confident).Select(l => l.Id), StringComparer.OrdinalIgnoreCase);
            if (applied.Count > 0)
            {
                HashSet<string> namesBefore = new HashSet<string>(InternalDataManagement.AllRelations.Keys, StringComparer.OrdinalIgnoreCase);
                EngineExpandApplyResult done = EngineRelationExpand.Apply(plan, null, applied, dryRun);
                outcome.Joined = done.Joined;
                outcome.Created = done.Created;
                outcome.Skipped.AddRange(done.Skipped.Take(20));
                outcome.Problems.AddRange(done.Problems.Take(10));
                // (a dry run took the profile back already: what it would place)
                outcome.Placed = dryRun
                    ? plan.Lines.Where(l => applied.Contains(l.Id)).Sum(l => l.Commands.Count)
                    : done.CommandsAdded + plan.Lines.Where(l => l.Kind == "new" && applied.Contains(l.Id) && !namesBefore.Contains(l.Relation) && InternalDataManagement.AllRelations.ContainsKey(l.Relation)).Sum(l => l.Commands.Count);
            }
            outcome.Applied.AddRange(plan.Lines.Where(l => applied.Contains(l.Id)).Select(l => l.Id));
            List<EngineExpandLine> open = plan.Lines.Where(l => !applied.Contains(l.Id)).ToList();
            outcome.Open.AddRange(open.Select(l => l.Id));
            outcome.ToCheck = open.Count(l => l.Kind != "unplaced" || l.Essential);
            outcome.NotPlaced = open.Count(l => l.Kind == "unplaced");
            if (open.Count > 0 && !dryRun)
            {
                EngineExpandPlan review = Review(plan, applied);
                outcome.ReviewPlan = ReviewFile(knownFile, change.Target);
                Directory.CreateDirectory(Path.GetDirectoryName(outcome.ReviewPlan) ?? Folder());
                ProfileHistory.WriteFileAtomic(outcome.ReviewPlan, new UTF8Encoding(false).GetBytes(EngineSerialization.ToJson(review)), false);
            }
            return outcome;
        }

        // Only the commands given (and the lines that still have one).
        private static void KeepOnly(EngineExpandPlan plan, HashSet<string> ids)
        {
            foreach (EngineExpandLine line in plan.Lines)
                line.Commands = line.Commands.Where(c => ids.Contains(c.Id)).ToList();
            plan.Lines = plan.Lines.Where(l => l.Commands.Count > 0).ToList();
        }

        // The plan without what was applied: its lines count as covered before (the window's coverage starts there).
        private static EngineExpandPlan Review(EngineExpandPlan plan, HashSet<string> applied)
        {
            plan.Lines = plan.Lines.Where(l => !applied.Contains(l.Id)).ToList();
            foreach (EngineExpandFunction function in plan.Important)
            {
                if (function.Lines.Any(applied.Contains))
                    function.CoveredBefore = true;
                function.Lines = function.Lines.Where(id => !applied.Contains(id)).ToList();
            }
            foreach (EngineExpandCoverage coverage in plan.Coverage)
            {
                List<EngineExpandFunction> mine = plan.Important.Where(f => string.Equals(f.Target, coverage.Target, StringComparison.OrdinalIgnoreCase)).ToList();
                HashSet<string> selected = new HashSet<string>(plan.Lines.Where(l => l.Selected).Select(l => l.Id), StringComparer.Ordinal);
                coverage.ImportantBefore = mine.Count(f => f.CoveredBefore);
                coverage.ImportantAfter = mine.Count(f => f.CoveredBefore || f.Lines.Any(selected.Contains));
                coverage.Joins = plan.Lines.Count(l => l.Kind == "join" && l.Selected);
                coverage.New = plan.Lines.Count(l => l.Kind == "new" && l.Selected);
                coverage.NotPlaced = plan.Lines.Count(l => l.Kind == "unplaced");
            }
            plan.Notes.Insert(0, "Automatic expand placed the sure lines already; these are left for you.");
            return plan;
        }

        public static string ToText(EngineAutoExpandResult result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Automatic Expand");
            sb.AppendLine("Known: " + result.Known);
            sb.AppendLine("Baseline: " + result.Baseline);
            sb.AppendLine("Dry Run: " + result.DryRun);
            foreach (EngineAutoExpandChange change in result.Changes)
                sb.AppendLine("New: " + change.Target + " (" + change.Kind + ", " + change.Count.ToString(CultureInfo.InvariantCulture) + " commands)");
            foreach (EngineAutoExpandOutcome target in result.Targets)
            {
                sb.AppendLine("Target: " + target.Target + " | " + target.Title + " | placed " + target.Placed.ToString(CultureInfo.InvariantCulture) + " | joined " + target.Joined.ToString(CultureInfo.InvariantCulture) +
                              " | created " + target.Created.ToString(CultureInfo.InvariantCulture) + " | to check " + target.ToCheck.ToString(CultureInfo.InvariantCulture) + " | not placed " + target.NotPlaced.ToString(CultureInfo.InvariantCulture) +
                              (target.ReviewPlan.Length > 0 ? " | review " + target.ReviewPlan : string.Empty));
                foreach (string problem in target.Problems)
                    sb.AppendLine("  Problem: " + problem);
            }
            sb.AppendLine(result.Note);
            foreach (string warning in result.Warnings.Distinct().Take(10))
                sb.AppendLine("Warning: " + warning);
            return sb.ToString();
        }
    }

    // ---- the file of what JoyPro knew (<data>\AutoExpand\<profile id>.json) ----

    public sealed class EngineAutoExpandKnownTarget
    {
        public string Target { get; set; }
        public List<string> Ids { get; set; }

        public EngineAutoExpandKnownTarget()
        {
            Target = string.Empty;
            Ids = new List<string>();
        }
    }

    public sealed class EngineAutoExpandKnown
    {
        public int Version { get; set; }
        // Installed targets ("DCS|F-16C_50", "FalconBMS|FalconBMS").
        public List<string> Installed { get; set; }
        // The command ids of the targets the profile has.
        public List<EngineAutoExpandKnownTarget> Targets { get; set; }

        public EngineAutoExpandKnown()
        {
            Version = 1;
            Installed = new List<string>();
            Targets = new List<EngineAutoExpandKnownTarget>();
        }
    }

    public sealed class EngineAutoExpandChange
    {
        public string Target { get; set; }
        public string Title { get; set; }
        // new-target (installed, nothing of it in the profile) or new-commands (a target of the profile got commands)
        public string Kind { get; set; }
        public int Count { get; set; }
        public List<string> Ids { get; set; }

        public EngineAutoExpandChange()
        {
            Target = Title = Kind = string.Empty;
            Ids = new List<string>();
        }
    }

    public sealed class EngineAutoExpandCheck
    {
        public string Known { get; set; }
        public bool Baseline { get; set; }
        public List<EngineAutoExpandChange> Changes { get; set; }

        public EngineAutoExpandCheck()
        {
            Known = string.Empty;
            Changes = new List<EngineAutoExpandChange>();
        }
    }

    public sealed class EngineAutoExpandOutcome
    {
        public string Target { get; set; }
        public string Title { get; set; }
        public string Kind { get; set; }
        public string Game { get; set; }
        public string Plane { get; set; }
        public int NewCommands { get; set; }
        // Commands that went onto the user's devices (into his relations or in new relations).
        public int Placed { get; set; }
        public int Joined { get; set; }
        public int Created { get; set; }
        // Open lines to decide (not sure, a conflict) and important functions without a free input.
        public int ToCheck { get; set; }
        public int NotPlaced { get; set; }
        // The plan of the open lines (the Expand window reads it); empty when nothing is open.
        public string ReviewPlan { get; set; }
        public List<string> Applied { get; set; }
        public List<string> Open { get; set; }
        public List<string> Skipped { get; set; }
        public List<string> Problems { get; set; }

        public EngineAutoExpandOutcome()
        {
            Target = Title = Kind = Game = Plane = ReviewPlan = string.Empty;
            Applied = new List<string>();
            Open = new List<string>();
            Skipped = new List<string>();
            Problems = new List<string>();
        }
    }

    public sealed class EngineAutoExpandResult
    {
        public string Known { get; set; }
        public bool Baseline { get; set; }
        public bool DryRun { get; set; }
        public bool Changed { get; set; }
        public List<EngineAutoExpandChange> Changes { get; set; }
        public List<EngineAutoExpandOutcome> Targets { get; set; }
        // The games with something placed (the export the notice offers).
        public List<string> Games { get; set; }
        public string Note { get; set; }
        public List<string> Warnings { get; set; }

        public EngineAutoExpandResult()
        {
            Known = Note = string.Empty;
            Changes = new List<EngineAutoExpandChange>();
            Targets = new List<EngineAutoExpandOutcome>();
            Games = new List<string>();
            Warnings = new List<string>();
        }
    }

    internal static partial class Program
    {
        // relations expand auto [--known <file>] [--baseline] [--dry-run] [--llm off|auto|on] [--modifiers N] [--grip ...]
        private static int RelationExpandAutoCommand(List<string> args, string outPath, bool textOutput)
        {
            List<string> warnings = new List<string>();
            string known = PopOptionValue(args, "--known");
            bool baseline = PopFlag(args, "--baseline");
            bool dryRun = PopFlag(args, "--dry-run");
            EngineRelationExpand.Options options = new EngineRelationExpand.Options();
            string llm = (PopOptionValue(args, "--llm") ?? "off").Trim().ToLowerInvariant();
            if (!EngineNlGroup.LlmModes.Contains(llm))
                return Fail("Invalid --llm value: " + llm + ". Use " + string.Join(", ", EngineNlGroup.LlmModes) + ".");
            options.Llm = llm;
            string modifiers = PopOptionValue(args, "--modifiers");
            if (modifiers != null)
            {
                int parsed;
                if (!int.TryParse(modifiers, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) || parsed < 0 || parsed > 8)
                    return Fail("--modifiers takes 0 to 8.");
                options.Modifiers = parsed;
            }
            string error = ParseSetupDeviceChoices(args, out options.Choices);
            if (error != null)
                return Fail(error);
            if (args.Count > 0)
                return Fail("Unknown relations expand auto argument(s): " + string.Join(" ", args));
            if (string.IsNullOrWhiteSpace(known))
            {
                if (string.IsNullOrWhiteSpace(EngineProfileHistory.ProfilePath))
                    return Fail("relations expand auto needs --profile (or --known <file>).");
                known = EngineAutoExpand.KnownFile(EngineProfileHistory.ProfilePath);
            }
            EngineAutoExpandResult result = EngineAutoExpand.Run(NormalizePath(known), baseline, dryRun, options, warnings);
            result.Warnings.AddRange(warnings.Distinct().Take(10));
            if (result.Changed && !dryRun)
            {
                InternalDataManagement.ResyncBindsToMods();
                InternalDataManagement.ResyncRelations();
                InternalDataManagement.RecalcFigures();
                // (the GUI's own words for the change win)
                if (string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                    EngineProfileHistory.Note = result.Note;
                // One version of its own, so one undo takes exactly the automatic expand back.
                EngineProfileHistory.NoCoalesce = true;
            }
            else
            {
                CommandChangedNothing = true;
            }
            EmitPayload(textOutput ? EngineAutoExpand.ToText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }
    }
}
