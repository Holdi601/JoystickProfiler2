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
    // "Expand my relations" (docs/relation-builder.md#expand): the user starts a new aircraft or game; JoyPro looks at
    // every relation of the profile and makes a PLAN, nothing changes before Apply:
    //   1. joins: a relation whose function the target has too gets the target's command as one more action (Fill:
    //      the function catalog, the suggestions, optionally the local AI). Its name, groups, modifiers and input stay;
    //      a join that would make the relation's input do two things in the target is shown unticked.
    //   2. new relations: the target's functions that no relation has yet are laid out by the Setup wizard's planner on
    //      the inputs that are free in the target, in the user's style learned from the profile (where he puts each
    //      function and each kind of function, how many modifiers he uses, his name prefix per game, his groups). His
    //      relations are never moved, rebound or renamed.
    //   3. not placed: the target's functions without a free input, with the planner's reason.
    // The plan lists the coverage of the target's important functions (flight controls, weapons, countermeasures,
    // sensors used often) before and after; the GUI recomputes it when lines are unticked. Apply writes the ticked lines
    // in one history version (one Undo).
    //   relations expand targets [--json]                                 every aircraft / game with "in profile" / "new"
    //   relations expand --target <t1,t2> [--out-plan <file>] [--llm off|auto|on] [--modifiers N] [--placement ...]
    //                                     [--role ...] [--grip ...] [--add-device ...]
    //   relations expand --apply --plan-file <file> [--skip <ids>] [--only <ids>] [--dry-run]
    //   relations expand auto [--known <file>] [--baseline] ...           the automatic expand (EngineAutoExpand)
    internal static class EngineRelationExpand
    {
        // ------------------------------------------------------------------------------------------------------
        // Targets
        // ------------------------------------------------------------------------------------------------------

        // "DCS:FA-18C_hornet", "FA-18C_hornet", "F/A-18C", "FalconBMS", "Falcon BMS", "StarCitizen" -> "GAME|plane".
        public static List<string> ResolveTargets(IEnumerable<string> raw, List<string> unresolved)
        {
            List<string> found = new List<string>();
            List<string> dcsPlanes = EngineRelationFill.DcsPlanes();
            List<string> games = EngineRelationFill.Games();
            foreach (string token in raw.SelectMany(r => (r ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)).Select(t => t.Trim()).Where(t => t.Length > 0))
            {
                List<string> hits = new List<string>();
                int colon = token.IndexOf(':');
                int bar = token.IndexOf('|');
                int split = colon > 0 ? colon : bar;
                if (split > 0)
                {
                    string game = token.Substring(0, split).Trim();
                    string plane = token.Substring(split + 1).Trim();
                    string gameId = EngineAutoGroup.IsDcs(game) ? "DCS" : games.FirstOrDefault(g => string.Equals(g, game, StringComparison.OrdinalIgnoreCase)) ?? GameInstalls.Resolve(game);
                    if (gameId == "DCS")
                    {
                        string exact = dcsPlanes.FirstOrDefault(p => string.Equals(p, plane, StringComparison.OrdinalIgnoreCase));
                        if (exact != null)
                            hits.Add("DCS|" + exact);
                        else
                            hits.AddRange(EngineRelationFill.Resolve(plane).Where(t => EngineRelationFill.GameOf(t) == "DCS"));
                    }
                    else if (gameId.Length > 0 && games.Contains(gameId, StringComparer.OrdinalIgnoreCase))
                    {
                        hits.Add(gameId + "|" + gameId);
                    }
                }
                else
                {
                    string exact = dcsPlanes.FirstOrDefault(p => string.Equals(p, token, StringComparison.OrdinalIgnoreCase));
                    string game = games.FirstOrDefault(g => string.Equals(g, token, StringComparison.OrdinalIgnoreCase));
                    if (exact != null)
                        hits.Add("DCS|" + exact);
                    else if (game != null)
                        hits.Add(game + "|" + game);
                    else
                        hits.AddRange(EngineRelationFill.Resolve(token));
                }
                if (hits.Count == 0)
                    unresolved.Add(token);
                foreach (string hit in hits)
                {
                    if (!found.Contains(hit, StringComparer.OrdinalIgnoreCase))
                        found.Add(hit);
                }
            }
            return found;
        }

        // Every aircraft and game the planner knows, with what the profile has of it: the GUI's target tree and the Start
        // page's "new module / game" card.
        public static EngineExpandTargets Targets(List<string> warnings)
        {
            EngineExpandTargets result = new EngineExpandTargets();
            List<string> games = Directory.Exists(EngineSetupWizard.FunctionsFolder())
                ? Directory.GetFiles(EngineSetupWizard.FunctionsFolder(), "*.tsv").Select(Path.GetFileNameWithoutExtension).Where(n => n.IndexOf('.') < 0).ToList()
                : new List<string>();
            List<SetupAircraft> aircraft = EngineSetupWizard.Aircraft(games, warnings);
            Dictionary<string, int> inProfile = ProfileCounts();
            Dictionary<string, string> installed = Program.InstalledDcsModulesForExpand(warnings);
            HashSet<string> installedGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Environment.GetEnvironmentVariable(GameInstalls.DetectionVariable) != "off" || games.Any(g => GameInstalls.OverrideFolder(g) != null))
            {
                foreach (string game in aircraft.Where(a => !EngineAutoGroup.IsDcs(a.Game)).Select(a => a.Game).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        GameInstall install = GameInstalls.Find(game, warnings);
                        if (install != null && install.Installed && !install.Disabled)
                            installedGames.Add(game);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                    {
                        warnings.Add(game + ": " + ex.Message);
                    }
                }
            }
            bool profileHasRelations = InternalDataManagement.AllRelations.Count > 0;
            foreach (SetupAircraft plane in aircraft.Where(a => a.Type != "layer"))
            {
                bool dcs = EngineAutoGroup.IsDcs(plane.Game);
                Dictionary<string, object> choice = Program.SetupAircraftChoice(plane, installed);
                int count;
                inProfile.TryGetValue((dcs ? "DCS|" : plane.Game + "|") + plane.Key, out count);
                bool isInstalled = dcs ? installed.ContainsKey(plane.Key) : installedGames.Contains(plane.Game);
                AircraftGrouping.Seat seat = AircraftGrouping.SeatOf(plane.Key);
                result.Targets.Add(new EngineExpandTarget
                {
                    Key = plane.Key,
                    Game = dcs ? "DCS" : plane.Game,
                    Name = dcs ? choice["Name"] as string ?? plane.Key : EngineGameWords.Label(plane.Game),
                    Module = choice["Module"] as string ?? plane.Key,
                    ClassTitle = SetupClasses.Title(plane.Class),
                    Parent = AircraftGrouping.PlaneOf(plane.Game, plane.Key),
                    Seat = dcs && Program.IsSecondSeat(plane.Key),
                    PseudoSeat = dcs && seat.Pseudo,
                    Installed = isInstalled,
                    ProfileActions = count,
                    // Installed (DCS module or game) and nothing of it in a profile that has relations: what the Start page offers.
                    New = isInstalled && count == 0 && profileHasRelations && !(dcs && seat.Pseudo)
                });
            }
            // A module counts as in the profile when any of its seats is (the WSO seat of a flown F-15E is no new module).
            HashSet<string> flownModules = new HashSet<string>(result.Targets.Where(t => t.ProfileActions > 0).Select(t => t.Game + "|" + t.Module), StringComparer.OrdinalIgnoreCase);
            foreach (EngineExpandTarget target in result.Targets.Where(t => t.New && flownModules.Contains(t.Game + "|" + t.Module)))
                target.New = false;
            result.NewTargets = result.Targets.Where(t => t.New && !t.Seat).Select(t => t.Game + "|" + t.Key).ToList();
            // Installed DCS modules whose commands JoyPro has not read yet (installed after the last command list refresh):
            // the window and the Start page offer the refresh. One entry per module (its seats and unit names share the
            // module's display name); a module with any name in the list is read.
            HashSet<string> read = new HashSet<string>(EngineRelationFill.DcsPlanes(), StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, KeyValuePair<string, string>> module in installed.GroupBy(p => p.Value.Length > 0 ? p.Value : p.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (module.Any(p => read.Contains(p.Key)) || module.All(p => AircraftGrouping.SeatOf(p.Key).Pseudo))
                    continue;
                result.NotRead.Add(new EngineExpandTarget { Key = module.First().Key, Game = "DCS", Name = module.Key, Module = module.First().Key, Installed = true });
            }
            result.Warnings.AddRange(warnings.Distinct());
            return result;
        }

        // Active actions per "DCS|plane" and "GAME|GAME" in the profile.
        private static Dictionary<string, int> ProfileCounts()
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Relation relation in InternalDataManagement.AllRelations.Values.Where(r => r != null && r.NODES != null))
            {
                foreach (string key in TickedTargets(relation))
                    counts[key] = (counts.ContainsKey(key) ? counts[key] : 0) + 1;
            }
            return counts;
        }

        private static IEnumerable<string> TickedTargets(Relation relation)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RelationItem node in (relation.NODES ?? new List<RelationItem>()).Where(n => n != null && !string.IsNullOrWhiteSpace(n.ID)))
            {
                string game = EngineRelationSuggest.GameKey(node.Game ?? string.Empty);
                if (game == "DCS")
                {
                    foreach (string plane in (node.AIRCRAFT ?? new Dictionary<string, bool>()).Where(p => p.Value).Select(p => p.Key))
                        set.Add("DCS|" + plane);
                }
                else if (node.AIRCRAFT == null || node.AIRCRAFT.Count == 0 || node.AIRCRAFT.Values.Any(a => a))
                {
                    set.Add(game + "|" + game);
                }
            }
            return set;
        }

        // Takes the load correction's entries of the targets out of the relations (RelationItem.AutoAdded: an aircraft new
        // in the command lists, put in by its id and never touched by the user): the plan places the commands itself.
        // DCS only, the game with aircraft of its own (another game's action without an entry would count as on).
        private static void DropAutoAdded(IEnumerable<string> targets)
        {
            HashSet<string> planes = new HashSet<string>(targets.Where(t => EngineRelationFill.GameOf(t) == "DCS").Select(EngineRelationFill.PlaneOf), StringComparer.OrdinalIgnoreCase);
            foreach (Relation relation in InternalDataManagement.AllRelations.Values.Where(r => planes.Count > 0 && r != null && r.NODES != null))
            {
                bool dropped = false;
                foreach (RelationItem node in relation.NODES.Where(n => n != null && n.AutoAdded != null && EngineRelationSuggest.GameKey(n.Game ?? string.Empty) == "DCS"))
                    dropped |= node.DropAutoAdded(planes);
                if (dropped)
                    relation.RecalculateElementCount();
            }
        }

        // The profile's commands: "GAME|id|plane" (non-DCS: plane = game) -> the relation that has it switched on. A
        // switched-off one is not in use: the load correction puts a new aircraft switched off into every relation that
        // has the id for another function (with the ids the modules share, the F-104G's thrust and brakes were "taken").
        private static Dictionary<string, string> UsedCommands()
        {
            Dictionary<string, string> used = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Relation> pair in InternalDataManagement.AllRelations.Where(p => p.Value != null))
            {
                foreach (RelationItem node in (pair.Value.NODES ?? new List<RelationItem>()).Where(n => n != null && !string.IsNullOrWhiteSpace(n.ID)))
                {
                    string game = EngineRelationSuggest.GameKey(node.Game ?? string.Empty);
                    if (game == "DCS")
                    {
                        foreach (string plane in (node.AIRCRAFT ?? new Dictionary<string, bool>()).Where(p => p.Value).Select(p => p.Key))
                            used[SetupPlanner.CommandKey("DCS", node.ID, plane)] = pair.Key;
                    }
                    else if (node.AIRCRAFT == null || node.AIRCRAFT.Count == 0 || node.AIRCRAFT.Values.Any(a => a))
                    {
                        used[SetupPlanner.CommandKey(game, node.ID, game)] = pair.Key;
                    }
                }
            }
            return used;
        }

        // ------------------------------------------------------------------------------------------------------
        // The plan
        // ------------------------------------------------------------------------------------------------------

        internal sealed class Options
        {
            public List<string> Targets = new List<string>();
            public string Llm = "off";
            public int? Modifiers;
            public double? Placement;
            public EngineSetupWizard.DeviceChoices Choices = new EngineSetupWizard.DeviceChoices();
        }

        public static EngineExpandPlan Plan(Options options, List<string> warnings)
        {
            EngineExpandPlan plan = new EngineExpandPlan();
            List<string> unresolved = new List<string>();
            List<string> targets = ResolveTargets(options.Targets, unresolved);
            plan.Unresolved.AddRange(unresolved);
            plan.Targets.AddRange(targets);
            if (targets.Count == 0)
            {
                plan.Summary = "Nothing to expand to: " + (unresolved.Count > 0 ? "not found: " + string.Join(", ", unresolved) : "no target given") + ".";
                return plan;
            }
            // (2.7.7) Targets flown with other grips on a base are planned one grip set at a time (EngineExpandGrips).
            if (targets.Count > 1 && EngineAircraftGrips.HasPerAircraft(options.Choices.AircraftGrips))
            {
                List<List<string>> sets = targets.GroupBy(t => EngineAircraftGrips.Signature(options.Choices.Grips, options.Choices.AircraftGrips, EngineRelationFill.GameOf(t), EngineRelationFill.PlaneOf(t)), StringComparer.Ordinal)
                    .Select(g => g.ToList()).ToList();
                if (sets.Count > 1)
                    return PlanPerGrip(options, sets, plan, warnings);
            }
            HashSet<string> targetSet = new HashSet<string>(targets, StringComparer.OrdinalIgnoreCase);
            ExpandGripContext grip = new ExpandGripContext(options.Choices, targets);
            plan.GripAnswers.AddRange(options.Choices.AircraftGrips.Select(g => g.Key + "=" + EngineAircraftGrips.AnswerValue(options.Choices.Grips, g.Key, g.Value)));
            // (a target without a grip answer on a base whose grip is known only per aircraft flies the grip known there: said)
            foreach (string target in targets)
            {
                string targetGame = EngineRelationFill.GameOf(target), targetPlane = EngineRelationFill.PlaneOf(target);
                foreach (string note in EngineAircraftGrips.AssumedNotes(options.Choices.Grips, options.Choices.AircraftGrips, targetGame, targetPlane, AircraftGrouping.DisplayName(targetGame, targetPlane)))
                {
                    if (!plan.Warnings.Contains(note))
                        plan.Warnings.Add(note);
                }
            }
            Snapshot snapshot = Snapshot.Take();
            // (the grip mapping reads the planner's catalog before the planner: read once)
            bool cachedCatalog = EngineSetupWizard.CacheCatalog;
            if (grip.Active)
                EngineSetupWizard.CacheCatalog = true;
            try
            {
                // What the load correction put in by the id alone is planned again, by the function.
                DropAutoAdded(targets);
                Dictionary<string, string> usedBefore = UsedCommands();

                // 1. Joins: the relations whose function the target has too (Fill: catalog, suggestions, optionally AI).
                EngineProgress.Step(0, 3, "Expanding your relations", "matching your relations");
                bool useModel = options.Llm == "on" || (options.Llm == "auto" && EngineLlm.TryGetUsableModel(out EngineLlm.ModelInfo _, out string _));
                EngineFillResult fill = EngineRelationFill.Run(targets, null, useModel, new List<string>());
                plan.Warnings.AddRange(fill.Warnings.Take(8));
                plan.LeftToYou.AddRange(fill.ButtonPositions);
                List<EngineExpandLine> joins = JoinCandidates(fill, targetSet, usedBefore);
                // (2.7.7) a relation bound on a grip the target does not fly with moves by its control's role
                HashSet<string> names = new HashSet<string>(InternalDataManagement.AllRelations.Keys, StringComparer.OrdinalIgnoreCase);
                List<EngineExpandLine> moved = EngineExpandGrips.MapByRole(joins, grip, names, GripLabel);
                ApplyInputGuard(joins.Where(l => l.Kind == "join").ToList());

                // The ticked joins go into the profile in memory: the planner then sees those commands as the user's own.
                foreach (EngineExpandLine line in joins.Where(l => l.Selected && l.Kind == "join"))
                    AddCommands(InternalDataManagement.AllRelations[line.Relation], line);
                EngineExpandGrips.AddInMemory(moved);

                // 2. New relations: the planner on the free inputs, in the user's style.
                EngineProgress.Step(1, 3, "Expanding your relations", "laying out the new functions");
                SetupRequest request;
                SetupPlan setupPlan = PlanNew(options, grip, targets, plan, warnings, out request);

                // 3. The lines.
                EngineProgress.Step(2, 3, "Expanding your relations", "the plan");
                Dictionary<string, List<string>> functionsOf = FunctionsOfCommands(request);
                foreach (EngineExpandLine line in joins)
                {
                    // (grouped by what the relation is to him: its own function first, else the target command's)
                    string own = RelationFunction(request, line.Relation);
                    line.Category = CategoryOf(request, own.Length > 0 ? own : line.Commands.SelectMany(c => FunctionsOf(functionsOf, c)).FirstOrDefault());
                    line.Function = line.Commands.SelectMany(c => FunctionsOf(functionsOf, c)).FirstOrDefault() ?? line.Function;
                }
                // (2.7.7) a function whose control the target's grip lacks is "not placed" with the reason (the user decides
                // where it goes; the planner's guess for it is dropped)
                List<EngineExpandLine> noControl = joins.Where(l => l.Kind == "unplaced" && l.Source == "grip").ToList();
                plan.Lines.AddRange(joins.Where(l => !noControl.Contains(l)));
                if (setupPlan != null)
                {
                    AddPlannerLines(plan, setupPlan, request, targetSet, usedBefore, grip);
                    // The planner's joins (his relation of the same name) obey the same input guard: the catalog joins
                    // are in the profile in memory by now, so an input that got the target there is not given it twice.
                    ApplyInputGuard(plan.Lines.Where(l => l.Kind == "join" && l.Source == "planner").ToList());
                }
                if (grip.Active)
                {
                    // The planner's joins by name move by role too; a join into a relation made by role here is part of it.
                    foreach (EngineExpandLine line in plan.Lines.Where(l => l.Kind == "join" && moved.Any(m => string.Equals(m.Relation, l.Relation, StringComparison.OrdinalIgnoreCase))).ToList())
                    {
                        EngineExpandLine into = moved.First(m => string.Equals(m.Relation, line.Relation, StringComparison.OrdinalIgnoreCase));
                        into.Commands.AddRange(line.Commands.Where(c => !into.Commands.Any(o => o.Game == c.Game && o.Id == c.Id && o.Plane == c.Plane)));
                        plan.Lines.Remove(line);
                    }
                    foreach (EngineExpandLine line in plan.Lines)
                        names.Add(line.Relation);
                    moved.AddRange(EngineExpandGrips.MapByRole(plan.Lines.Where(l => l.Source == "planner").ToList(), grip, names, GripLabel));
                    foreach (EngineExpandLine line in plan.Lines.Where(l => l.Kind == "unplaced" && l.Source == "grip").ToList())
                    {
                        plan.Lines.Remove(line);
                        noControl.Add(line);
                    }
                    EngineExpandGrips.Guard(plan.Lines, moved, ProfileClaims(moved), GripLabel);
                }
                foreach (EngineExpandLine line in noControl)
                {
                    Func<EngineExpandCommand, bool> mine = c => line.Commands.Any(o => o.Game == c.Game && o.Id == c.Id && o.Plane == c.Plane);
                    foreach (EngineExpandLine guess in plan.Lines.Where(l => l.Kind == "new" && l.Source == "planner" && l.Commands.Any(mine)).ToList())
                    {
                        guess.Commands.RemoveAll(c => mine(c));
                        if (guess.Commands.Count == 0)
                            plan.Lines.Remove(guess);
                    }
                    if (!plan.Lines.Any(l => l.Kind == "unplaced" && l.Commands.Any(mine)))
                        plan.Lines.Add(line);
                }
                Number(plan);
                Important(plan, request, targets, functionsOf, usedBefore);
                foreach (string target in targets)
                    plan.TargetTitles.Add(TargetTitle(request, target));
                foreach (EngineExpandLine line in plan.Lines)
                    line.TargetTitle = TargetTitle(request, line.Target);
            }
            finally
            {
                snapshot.Restore();
                if (grip.Active && !cachedCatalog)
                {
                    EngineSetupWizard.CacheCatalog = false;
                    EngineSetupWizard.ForgetCatalog();
                }
            }
            Summarize(plan);
            return plan;
        }

        // Fill's picks as join lines: one relation per target command (the best score), never a command a relation of
        // the profile already has.
        private static List<EngineExpandLine> JoinCandidates(EngineFillResult fill, HashSet<string> targets, Dictionary<string, string> usedBefore)
        {
            List<EngineExpandLine> lines = new List<EngineExpandLine>();
            Dictionary<string, EngineExpandLine> byCommand = new Dictionary<string, EngineExpandLine>(StringComparer.OrdinalIgnoreCase);
            foreach (EngineFillRelation entry in fill.Relations)
            {
                Relation relation;
                if (!InternalDataManagement.AllRelations.TryGetValue(entry.Relation, out relation) || relation == null)
                    continue;
                foreach (IGrouping<string, EngineFillAction> perTarget in entry.Actions.GroupBy(a => a.Game + "|" + a.Plane, StringComparer.OrdinalIgnoreCase))
                {
                    if (!targets.Contains(perTarget.Key))
                        continue;
                    EngineFillAction action = perTarget.OrderByDescending(a => a.Selected).ThenByDescending(a => a.Score).First();
                    string commandKey = SetupPlanner.CommandKey(action.Game, action.Id, action.Plane);
                    string owner;
                    if (usedBefore.TryGetValue(commandKey, out owner))
                        continue;
                    EngineExpandLine line = new EngineExpandLine
                    {
                        Kind = "join",
                        Target = perTarget.Key,
                        Relation = entry.Relation,
                        IsAxis = relation.ISAXIS,
                        Source = action.Source,
                        Confidence = action.Confidence,
                        // (Fill's words for the catalog match, shorter: it is the reason of most joins)
                        Why = ShortWhy(action.Why),
                        Score = action.Score,
                        Selected = action.Selected && !action.Ambiguous,
                        Function = action.Function ?? string.Empty,
                        Commands = { new EngineExpandCommand { Game = action.Game, Id = action.Id, Plane = action.Plane, Title = action.Title } }
                    };
                    DescribeBind(line, relation.NAME);
                    EngineExpandLine rival;
                    if (byCommand.TryGetValue(commandKey, out rival))
                    {
                        // The same command fits two relations: the better one keeps it.
                        bool better = (line.Selected && !rival.Selected) || (line.Selected == rival.Selected && (line.Score > rival.Score || (line.Score == rival.Score && line.Bound && !rival.Bound)));
                        if (!better)
                            continue;
                        lines.Remove(rival);
                    }
                    byCommand[commandKey] = line;
                    lines.Add(line);
                }
            }
            return lines.OrderBy(l => l.Relation, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Target, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Fill's words for the catalog match, shorter (it is the reason of most joins).
        private static string ShortWhy(string why)
        {
            const string Catalog = "same function in the manual-checked catalog (Auto Group)";
            return why != null && why.StartsWith(Catalog, StringComparison.Ordinal) ? "same function (function catalog)" + why.Substring(Catalog.Length) : why ?? string.Empty;
        }

        // (2.7.7) The inputs the profile's relations (not the ones made by role in memory) use in each of their targets.
        private static Dictionary<string, string> ProfileClaims(List<EngineExpandLine> moved)
        {
            Dictionary<string, string> claims = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Relation> pair in InternalDataManagement.AllRelations.Where(p => p.Value != null))
            {
                if (moved.Any(m => string.Equals(m.Relation, pair.Key, StringComparison.OrdinalIgnoreCase)))
                    continue;
                Bind bind;
                if (!InternalDataManagement.AllBinds.TryGetValue(pair.Key, out bind) || bind == null || string.IsNullOrWhiteSpace(bind.Joystick))
                    continue;
                string input = pair.Value.ISAXIS ? bind.JAxis : bind.JButton;
                if (string.IsNullOrWhiteSpace(input))
                    continue;
                Modifier modifier = bind.AllReformers != null && bind.AllReformers.Count > 0 ? Modifier.ReformerToMod(bind.AllReformers[0]) : null;
                foreach (string target in TickedTargets(pair.Value))
                {
                    string key = EngineExpandGrips.Claim(target, bind.Joystick, input, modifier == null ? string.Empty : modifier.name ?? string.Empty);
                    if (!claims.ContainsKey(key))
                        claims[key] = pair.Key;
                }
            }
            return claims;
        }

        // (2.7.7) Targets flown with different grips: one plan per grip set, then one list (ids and names unique).
        private static EngineExpandPlan PlanPerGrip(Options options, List<List<string>> sets, EngineExpandPlan plan, List<string> warnings)
        {
            HashSet<string> names = new HashSet<string>(InternalDataManagement.AllRelations.Keys, StringComparer.OrdinalIgnoreCase);
            int j = 0, n = 0, u = 0;
            foreach (List<string> set in sets)
            {
                Options one = new Options { Llm = options.Llm, Modifiers = options.Modifiers, Placement = options.Placement, Choices = options.Choices };
                one.Targets.AddRange(set);
                EngineExpandPlan part = Plan(one, warnings);
                Dictionary<string, string> ids = new Dictionary<string, string>(StringComparer.Ordinal);
                Dictionary<string, string> renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (EngineExpandLine line in part.Lines)
                {
                    string id = line.Kind == "join" ? "j" + (++j).ToString(CultureInfo.InvariantCulture)
                        : line.Kind == "new" ? "n" + (++n).ToString(CultureInfo.InvariantCulture) : "u" + (++u).ToString(CultureInfo.InvariantCulture);
                    ids[line.Id] = id;
                    line.Id = id;
                    if (line.Kind == "new")
                    {
                        string unique = line.Relation;
                        for (int i = 2; names.Contains(unique); i++)
                            unique = line.Relation + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                        if (unique != line.Relation)
                            renamed[line.Relation] = unique;
                        line.Relation = unique;
                        names.Add(unique);
                    }
                }
                foreach (EngineExpandModifier modifier in part.Modifiers)
                {
                    EngineExpandModifier same = plan.Modifiers.FirstOrDefault(m => m.Name == modifier.Name);
                    if (same == null)
                    {
                        plan.Modifiers.Add(modifier);
                        continue;
                    }
                    if (same.Device == modifier.Device && string.Equals(same.Input, modifier.Input, StringComparison.OrdinalIgnoreCase))
                        continue;
                    // (a new modifier of this name on another button in the other grip set: its relations wait for a second expand)
                    foreach (EngineExpandLine line in part.Lines.Where(l => l.Kind == "new" && l.Modifier == modifier.Name))
                    {
                        line.Selected = false;
                        line.Why = "the modifier \"" + modifier.Name + "\" is planned on another button for the other aircraft; expand to " + line.TargetTitle + " on its own; " + line.Why;
                    }
                }
                foreach (EngineExpandFunction function in part.Important)
                {
                    function.Lines = function.Lines.Select(l => ids.ContainsKey(l) ? ids[l] : l).ToList();
                    function.NotPlaced = function.NotPlaced.Select(l => ids.ContainsKey(l) ? ids[l] : l).ToList();
                }
                plan.Lines.AddRange(part.Lines);
                plan.Important.AddRange(part.Important);
                plan.Coverage.AddRange(part.Coverage);
                plan.TargetTitles.AddRange(part.TargetTitles);
                plan.Style.AddRange(part.Style.Where(s => !plan.Style.Contains(s)));
                plan.LeftToYou.AddRange(part.LeftToYou.Where(s => !plan.LeftToYou.Contains(s)));
                plan.Notes.AddRange(part.Notes.Where(s => !plan.Notes.Contains(s)));
                plan.Warnings.AddRange(part.Warnings.Where(s => !plan.Warnings.Contains(s)));
                plan.GripAnswers.AddRange(part.GripAnswers.Where(s => !plan.GripAnswers.Contains(s)));
            }
            plan.Lines = plan.Lines.OrderBy(l => CategoryOrder(l.Category)).ThenBy(l => KindOrder(l.Kind)).ThenBy(l => l.Relation, StringComparer.OrdinalIgnoreCase).ToList();
            Summarize(plan);
            return plan;
        }

        // A relation's input must not do two things in the target: a join onto an input whose other relation already
        // has (or gets) the target is unticked with the reason.
        private static void ApplyInputGuard(List<EngineExpandLine> joins)
        {
            Dictionary<string, Dictionary<string, string>> claimed = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Relation> pair in InternalDataManagement.AllRelations.Where(p => p.Value != null))
            {
                string key = InputKey(pair.Key);
                if (key.Length == 0)
                    continue;
                Dictionary<string, string> planes;
                if (!claimed.TryGetValue(key, out planes))
                    claimed[key] = planes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string target in TickedTargets(pair.Value))
                {
                    if (!planes.ContainsKey(target))
                        planes[target] = pair.Key;
                }
            }
            foreach (EngineExpandLine line in joins.OrderByDescending(l => l.Selected).ThenByDescending(l => l.Score).ThenBy(l => l.Relation, StringComparer.OrdinalIgnoreCase))
            {
                string key = InputKey(line.Relation);
                if (key.Length == 0)
                    continue;
                Dictionary<string, string> planes = claimed[key];
                string other;
                if (planes.TryGetValue(line.Target, out other) && !string.Equals(other, line.Relation, StringComparison.OrdinalIgnoreCase))
                {
                    if (line.Selected)
                    {
                        line.Selected = false;
                        line.Conflict = other;
                        line.Why = "its input already does \"" + other + "\" in " + PlaneLabel(line.Target) + (line.Why.Length > 0 ? "; " + line.Why : string.Empty);
                    }
                    continue;
                }
                if (line.Selected)
                    planes[line.Target] = line.Relation;
            }
        }

        // "device|INPUT|modifiers" of a relation's bind; empty when unbound.
        private static string InputKey(string relationName)
        {
            Bind bind;
            Relation relation;
            if (!InternalDataManagement.AllBinds.TryGetValue(relationName, out bind) || bind == null || string.IsNullOrWhiteSpace(bind.Joystick) ||
                !InternalDataManagement.AllRelations.TryGetValue(relationName, out relation) || relation == null)
                return string.Empty;
            string input = relation.ISAXIS ? bind.JAxis : bind.JButton;
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;
            return Program.DeviceProduct(bind.Joystick) + "|" + input.Trim().ToUpperInvariant() + "|" + string.Join("+", (bind.AllReformers ?? new List<string>()).Select(r => (r ?? string.Empty).Trim()).OrderBy(r => r, StringComparer.Ordinal));
        }

        private static void DescribeBind(EngineExpandLine line, string relationName)
        {
            Bind bind;
            Relation relation;
            if (!InternalDataManagement.AllBinds.TryGetValue(relationName, out bind) || bind == null || string.IsNullOrWhiteSpace(bind.Joystick) ||
                !InternalDataManagement.AllRelations.TryGetValue(relationName, out relation) || relation == null)
                return;
            string input = relation.ISAXIS ? bind.JAxis : bind.JButton;
            if (string.IsNullOrWhiteSpace(input))
                return;
            line.Bound = true;
            line.Device = bind.Joystick;
            line.Input = input.Trim();
            Modifier modifier = bind.AllReformers != null && bind.AllReformers.Count > 0 ? Modifier.ReformerToMod(bind.AllReformers[0]) : null;
            line.Modifier = modifier == null ? string.Empty : modifier.name ?? string.Empty;
            line.InputText = InputText(line.Device, line.Input, string.Empty, line.Modifier);
        }

        private static void AddCommands(Relation relation, EngineExpandLine line)
        {
            foreach (EngineExpandCommand command in line.Commands)
            {
                if (command.Game == "DCS")
                    relation.AddNode(command.Id, "DCS", relation.ISAXIS, command.Plane);
                else
                    relation.AddNode(command.Id, command.Game, relation.ISAXIS);
            }
        }

        // The planner for the target's functions no relation has, on the inputs free in the target.
        private static SetupPlan PlanNew(Options options, ExpandGripContext grip, List<string> targets, EngineExpandPlan plan, List<string> warnings, out SetupRequest request)
        {
            List<SetupInput> inputs;
            List<SetupDevice> devices = EngineSetupWizard.Devices(grip.TargetChoices(), warnings, out inputs);
            SetupOptions setup = new SetupOptions();
            setup.Games = targets.Select(EngineRelationFill.GameOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            setup.OnlyAircraft = targets.Where(t => EngineRelationFill.GameOf(t) == "DCS").Select(EngineRelationFill.PlaneOf).ToList();
            setup.Priorities.Add(targets.Select(EngineRelationFill.PlaneOf).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            setup.HeadTracking = EngineSetupWizard.ProfileHeadTrackingAnswer() == "yes";
            // His modifier use: as many as his binds use, on his own modifier buttons; their layers are used like his (a
            // user who shifts gets shifted functions where they cover no less), none for a user without modifiers.
            int usedModifiers = UsedModifierNames().Count;
            setup.Modifiers = options.Modifiers ?? Math.Min(usedModifiers, 3);
            setup.PreferFewer = setup.Modifiers == 0;
            setup.ForcedModifierLimit = Math.Min(setup.ForcedModifierLimit, setup.Modifiers);
            if (options.Placement.HasValue)
                setup.Realism = options.Placement.Value;
            request = EngineSetupWizard.Request(devices, inputs, setup, null, warnings);
            plan.Style.Add(usedModifiers == 0 ? "Modifiers: you use none, so the new relations use none." :
                "Modifiers: you use " + usedModifiers.ToString(CultureInfo.InvariantCulture) + " (" + string.Join(", ", UsedModifierNames().Take(3)) + "); the new relations may use " +
                setup.Modifiers.ToString(CultureInfo.InvariantCulture) + ", on your own modifier buttons.");
            if (!devices.Any(d => SetupRoles.Binds(d.Role)))
            {
                plan.Notes.Add("No device to lay out on is connected: only the joins are planned; connect your devices and plan again for new relations.");
                return null;
            }
            // His relations stay exactly as they are: never moved, rebound (an unbound one stays unbound) or renamed.
            foreach (SetupExistingRelation existing in request.Existing)
            {
                existing.Missing = false;
                if (existing.Device.Length == 0 || existing.Input.Length == 0)
                {
                    existing.Device = "(unbound)";
                    existing.Input = "(unbound)";
                    existing.OnSetup = false;
                }
            }
            // His modifier buttons never get a function of their own (a shift that also fires a command).
            foreach (SetupModifierChoice modifier in request.ExistingModifiers)
            {
                SetupInput input = request.Inputs.FirstOrDefault(i => i.Device == modifier.Device && string.Equals(i.Input, modifier.Input, StringComparison.OrdinalIgnoreCase));
                SetupDevice device = request.Devices.FirstOrDefault(d => d.Device == modifier.Device);
                if (input == null || device == null || string.IsNullOrEmpty(input.Control))
                    continue;
                request.Options.Rules.Add(new SetupRule { Id = "your-modifier:" + modifier.Name, Controls = "^" + Regex.Escape(input.Control) + "$", Role = device.Role, Forbid = true });
            }
            EngineExpandGrips.SeparateOtherGrips(request, grip, new HashSet<string>(targets, StringComparer.OrdinalIgnoreCase));
            LearnStyle(request, plan);
            SetupPlan setupPlan = SetupPlanner.Plan(request);
            EngineSetupWizard.FlightAxesGuard(setupPlan, request);
            DropModeSwitchClashes(setupPlan);
            EngineSetupWizard.FillGameTexts(setupPlan);
            plan.Notes.AddRange(setupPlan.Notes.Where(n => n.StartsWith("New aircraft follow", StringComparison.Ordinal)));
            plan.Warnings.AddRange(setupPlan.Warnings.Take(5));
            plan.Modifiers.AddRange(setupPlan.Modifiers.Select(m => new EngineExpandModifier { Name = m.Name, Device = m.Device, Input = m.Input, Switch = m.Switch, Phase = m.Phase ?? string.Empty, Existing = InternalDataManagement.AllModifiers.ContainsKey(m.Name) }));
            return setupPlan;
        }

        // (expand matrix 2026-12-05: AJS37 and AH-64D CPG from an F-16 profile with a mode switch) A new relation on the
        // bare input of a button that has a mode-switch layer in the same aircraft would not work while the switch is on
        // that mode, and Apply refuses such a plan (SetupPlanEdit.Validate). The new relation goes to "not placed" with
        // the reason; the user's own relations are never the ones that go.
        private static void DropModeSwitchClashes(SetupPlan setupPlan)
        {
            HashSet<string> modes = new HashSet<string>(setupPlan.Modifiers.Where(m => m.Switch).Select(m => m.Name), StringComparer.Ordinal);
            if (modes.Count == 0)
                return;
            foreach (IGrouping<string, SetupPlanRelation> group in setupPlan.Relations.Where(r => !r.Removed && r.Device.Length > 0 && (r.Modifier.Length == 0 || modes.Contains(r.Modifier)))
                         .GroupBy(r => r.Device + "|" + r.Input.ToUpperInvariant(), StringComparer.Ordinal).ToList())
            {
                foreach (SetupPlanRelation layered in group.Where(r => r.Modifier.Length > 0).ToList())
                {
                    string phase = setupPlan.Modifiers.Where(m => m.Name == layered.Modifier).Select(m => m.Phase).FirstOrDefault() ?? string.Empty;
                    foreach (SetupPlanRelation plain in group.Where(r => r.Modifier.Length == 0 && !r.Removed).ToList())
                    {
                        if ((plain.Kept && layered.Kept) || layered.Removed || !SetupPlanEdit.Clash(plain, layered) || (!plain.Kept && plain.Phase.Length > 0 && plain.Phase != phase))
                            continue;
                        SetupPlanRelation drop = plain.Kept ? layered : plain;
                        SetupPlanRelation stays = drop == plain ? layered : plain;
                        drop.Removed = true;
                        setupPlan.NotPlaced.Add(new SetupNotPlaced
                        {
                            Relation = drop.Name, Function = drop.Function, Category = drop.Category, Aircraft = drop.Aircraft.ToList(), Items = drop.Items.ToList(),
                            Reason = "its free input does not work while the mode switch is on \"" + layered.Modifier + "\" (\"" + stays.Name + "\" is there)"
                        });
                    }
                }
            }
        }

        private static List<string> UsedModifierNames()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (Bind bind in InternalDataManagement.AllBinds.Values.Where(b => b != null && b.AllReformers != null))
            {
                foreach (string reformer in bind.AllReformers)
                {
                    Modifier parsed = Modifier.ReformerToMod(reformer);
                    if (parsed != null && !string.IsNullOrWhiteSpace(parsed.name))
                        names.Add(parsed.name);
                }
            }
            return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // The user's style as planner preferences: the control he uses for each function (same function, same
        // button, within the class of aircraft) and the device he puts each kind of function on.
        private static void LearnStyle(SetupRequest request, EngineExpandPlan plan)
        {
            int functionRules = 0;
            foreach (SetupExistingRelation existing in request.Existing.Where(e => e.Function.Length > 0 && e.OnSetup))
            {
                SetupInput input = request.Inputs.FirstOrDefault(i => i.Device == existing.Device && string.Equals(i.Input, existing.Input, StringComparison.OrdinalIgnoreCase));
                if (input == null || string.IsNullOrEmpty(input.Control))
                    continue;
                List<string> classes = existing.Nodes.Select(n =>
                {
                    SetupAircraft known;
                    return request.Aircraft.TryGetValue(SetupPlanner.NodeKey(n), out known) && !known.SharedLayer ? known.Class : string.Empty;
                }).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToList();
                string id = "your-style:" + existing.Function + ":" + input.Control;
                if (request.Options.Rules.Any(r => r.Id == id))
                    continue;
                request.Options.Rules.Add(new SetupRule
                {
                    Id = id,
                    Functions = "^" + Regex.Escape(existing.Function) + "$",
                    Class = classes.Count == 1 ? classes[0] : string.Empty,
                    Controls = "^" + Regex.Escape(input.Control) + "$",
                    Bonus = 2.0
                });
                functionRules++;
            }
            // Per kind of function (flight, weapons, systems, views): the device role most of his binds of it are on.
            Dictionary<string, Dictionary<string, int>> roles = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            foreach (SetupExistingRelation existing in request.Existing.Where(e => e.Function.Length > 0 && e.OnSetup))
            {
                SetupFunction function;
                SetupDevice device = request.Devices.FirstOrDefault(d => d.Device == existing.Device);
                if (device == null || device.Role.Length == 0 || !request.Functions.TryGetValue(existing.Function, out function))
                    continue;
                string category = SetupImportance.Category(function);
                Dictionary<string, int> counts;
                if (!roles.TryGetValue(category, out counts))
                    roles[category] = counts = new Dictionary<string, int>(StringComparer.Ordinal);
                counts[device.Role] = (counts.ContainsKey(device.Role) ? counts[device.Role] : 0) + 1;
            }
            List<string> learned = new List<string>();
            foreach (KeyValuePair<string, Dictionary<string, int>> category in roles.OrderBy(c => c.Key, StringComparer.Ordinal))
            {
                int total = category.Value.Values.Sum();
                KeyValuePair<string, int> top = category.Value.OrderByDescending(r => r.Value).ThenBy(r => r.Key, StringComparer.Ordinal).First();
                if (total < 4 || top.Value * 10 < total * 6)
                    continue;
                request.Options.Rules.Add(new SetupRule { Id = "your-style:" + category.Key + ":" + top.Key, Category = category.Key, Role = top.Key, Bonus = 0.8 });
                learned.Add(SetupImportance.CategoryTitle(category.Key) + " on the " + top.Key.Replace('-', ' '));
            }
            if (functionRules > 0)
                plan.Style.Add("Same function, same control: " + functionRules.ToString(CultureInfo.InvariantCulture) + " preference(s) from your binds.");
            if (learned.Count > 0)
                plan.Style.Add("Where you put each kind of function: " + string.Join("; ", learned) + ".");
        }

        // The planner's answer as lines: relations of the user that get target commands by name, new relations on an
        // input, functions it could not place.
        private static void AddPlannerLines(EngineExpandPlan plan, SetupPlan setupPlan, SetupRequest request, HashSet<string> targets, Dictionary<string, string> usedBefore, ExpandGripContext grip = null)
        {
            HashSet<string> taken = new HashSet<string>(plan.Lines.SelectMany(l => l.Commands).Select(c => SetupPlanner.CommandKey(c.Game, c.Id, c.Plane)), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> prefixes = NamePrefixes();
            Dictionary<string, List<string>> groups = LearnedGroups(request);
            HashSet<string> names = new HashSet<string>(InternalDataManagement.AllRelations.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (SetupPlanRelation relation in setupPlan.Relations.Where(r => !r.Removed))
            {
                List<SetupNode> nodes = relation.Nodes.Where(n => targets.Contains(TargetOf(n)) && !taken.Contains(Key(n)) && !usedBefore.ContainsKey(Key(n))).ToList();
                if (nodes.Count == 0)
                    continue;
                string profileName = relation.KeptName.Length > 0 && !InternalDataManagement.AllRelations.ContainsKey(relation.Name) && InternalDataManagement.AllRelations.ContainsKey(relation.KeptName)
                    ? relation.KeptName : relation.Name;
                // (2.7.7) a relation of his on another grip: the planner's placement is a new relation for the target
                bool separated = grip != null && grip.Separated.Contains(profileName);
                bool existing = InternalDataManagement.AllRelations.ContainsKey(profileName) && !separated;
                if (existing)
                {
                    Relation own = InternalDataManagement.AllRelations[profileName];
                    if (own.ISAXIS != relation.IsAxis)
                        continue;
                    // A relation of his of the same name: the target's commands join it, its bind (or none) stays.
                    foreach (IGrouping<string, SetupNode> perTarget in nodes.GroupBy(TargetOf, StringComparer.OrdinalIgnoreCase))
                    {
                        EngineExpandLine line = new EngineExpandLine
                        {
                            Kind = "join", Target = perTarget.Key, Relation = profileName, IsAxis = own.ISAXIS, Source = "planner", Confidence = "high",
                            Why = "your relation of this function (Setup wizard planner)", Selected = true, Function = relation.Function, Category = relation.Category, Score = 90
                        };
                        line.Commands.AddRange(perTarget.Select(n => Command(n, relation)));
                        NoteToCheck(line);
                        DescribeBind(line, profileName);
                        plan.Lines.Add(line);
                    }
                    foreach (SetupNode node in nodes)
                        taken.Add(Key(node));
                    continue;
                }
                if (relation.Kept || relation.Device.Length == 0)
                    continue;   // not placed: the NotPlaced list says why
                string game = TargetOf(nodes[0]).Split('|')[0];
                string prefix;
                string name = prefixes.TryGetValue(game, out prefix) && !relation.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? prefix + relation.Name : relation.Name;
                if (separated && names.Contains(name))
                    name = Regex.Replace(name, @"\s*\[[^\]]*\]$", string.Empty) + " [" + GripLabel(TargetOf(nodes[0])) + "]";
                string unique = name;
                for (int i = 2; names.Contains(unique); i++)
                    unique = name + " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                names.Add(unique);
                List<string> learnedGroups;
                EngineExpandLine created = new EngineExpandLine
                {
                    Kind = "new",
                    Target = TargetOf(nodes[0]),
                    Relation = unique,
                    IsAxis = relation.IsAxis,
                    Function = relation.Function,
                    FunctionName = relation.FunctionName,
                    Category = relation.Category,
                    Device = relation.Device,
                    Input = relation.Input,
                    Modifier = relation.Modifier,
                    Phase = relation.Phase ?? string.Empty,
                    Control = relation.Control,
                    Label = relation.Label,
                    InputText = InputText(relation.Device, relation.Input, relation.Label, relation.Modifier),
                    Why = relation.Reason,
                    Source = "planner",
                    Confidence = "high",
                    Selected = true,
                    Bound = true,
                    Overlap = relation.Overlap.ToList(),
                    Groups = groups.TryGetValue(relation.Category, out learnedGroups) ? learnedGroups.ToList() : new List<string>()
                };
                created.Commands.AddRange(nodes.Select(n => Command(n, relation)));
                NoteToCheck(created);
                created.Targets.AddRange(nodes.Select(TargetOf).Distinct(StringComparer.OrdinalIgnoreCase));
                plan.Lines.Add(created);
                foreach (SetupNode node in nodes)
                    taken.Add(Key(node));
            }
            foreach (SetupNotPlaced missing in setupPlan.NotPlaced)
            {
                List<SetupPlanItem> items = missing.Items.Where(i => targets.Contains(ItemTarget(i)) && !taken.Contains(SetupPlanner.CommandKey(i.Game, i.Action, ItemPlane(i)))).ToList();
                if (items.Count == 0)
                    continue;
                EngineExpandLine line = new EngineExpandLine
                {
                    Kind = "unplaced",
                    Target = ItemTarget(items[0]),
                    Relation = Regex.Replace(missing.Relation, @"\s*\[[^\]]*\]$", string.Empty),
                    Function = missing.Function,
                    Category = missing.Category,
                    Why = missing.Reason,
                    Essential = missing.Essential,
                    Selected = false
                };
                line.Commands.AddRange(items.Select(i => new EngineExpandCommand { Game = i.Game, Id = i.Action, Plane = ItemPlane(i), Title = i.GameTitle }));
                line.Targets.AddRange(items.Select(ItemTarget).Distinct(StringComparer.OrdinalIgnoreCase));
                plan.Lines.Add(line);
            }
        }

        // A command JoyPro knows by its title only (an aircraft newer than the function catalog) is to check: the
        // automatic expand leaves it in the review list (EngineAutoExpand.Confident).
        private static void NoteToCheck(EngineExpandLine line)
        {
            if (!line.Commands.Any(c => EngineCatalogFallback.ToCheck(c.Game, c.Plane, c.Id)))
                return;
            line.Confidence = "medium";
            line.Why = (string.IsNullOrEmpty(line.Why) ? string.Empty : line.Why + "; ") + EngineRelationFill.ToCheckWhy;
        }

        private static EngineExpandCommand Command(SetupNode node, SetupPlanRelation relation)
        {
            SetupPlanItem item = relation.Items.FirstOrDefault(i => string.Equals(i.Action, node.Action, StringComparison.OrdinalIgnoreCase) && string.Equals(i.Game, node.Game, StringComparison.OrdinalIgnoreCase));
            string game = EngineAutoGroup.IsDcs(node.Game) ? "DCS" : node.Game;
            return new EngineExpandCommand
            {
                Game = game,
                Id = node.Action,
                Plane = game == "DCS" ? node.Aircraft : game,
                Title = item != null && item.GameTitle.Length > 0 ? item.GameTitle : EngineActionInfo.Readable(game, node.Action, string.Empty)
            };
        }

        private static string TargetOf(SetupNode node)
        {
            string game = EngineAutoGroup.IsDcs(node.Game) ? "DCS" : node.Game;
            return game == "DCS" ? "DCS|" + node.Aircraft : game + "|" + game;
        }

        private static string Key(SetupNode node)
        {
            string game = EngineAutoGroup.IsDcs(node.Game) ? "DCS" : node.Game;
            return SetupPlanner.CommandKey(game, node.Action, game == "DCS" ? node.Aircraft : game);
        }

        private static string ItemPlane(SetupPlanItem item)
        {
            if (!EngineAutoGroup.IsDcs(item.Game))
                return item.Game;
            return item.Seat.Length > 0 ? item.Seat : item.Plane;
        }

        private static string ItemTarget(SetupPlanItem item)
        {
            return EngineAutoGroup.IsDcs(item.Game) ? "DCS|" + ItemPlane(item) : item.Game + "|" + item.Game;
        }

        // His name prefix per game: most of his relations of only that game start with the same "SC - ", "BMS: ", "[X4] ".
        private static Dictionary<string, string> NamePrefixes()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Regex prefix = new Regex(@"^(\[[^\]]{1,12}\]\s*|[A-Za-z0-9]{2,8}\s*(?:-|:|_|\|)\s*)");
            foreach (IGrouping<string, KeyValuePair<string, Relation>> game in InternalDataManagement.AllRelations.Where(p => p.Value != null && p.Value.NODES != null && p.Value.NODES.Count > 0)
                         .Select(p => new { Pair = p, Games = p.Value.NODES.Where(n => n != null).Select(n => EngineRelationSuggest.GameKey(n.Game ?? string.Empty)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() })
                         .Where(x => x.Games.Count == 1).GroupBy(x => x.Games[0], x => x.Pair, StringComparer.OrdinalIgnoreCase))
            {
                List<string> found = game.Select(p => prefix.Match(p.Key)).Select(m => m.Success ? m.Value : string.Empty).ToList();
                if (found.Count < 5)
                    continue;
                IGrouping<string, string> top = found.Where(f => f.Length > 0).GroupBy(f => f, StringComparer.Ordinal).OrderByDescending(g => g.Count()).FirstOrDefault();
                if (top != null && top.Count() * 10 >= found.Count * 6)
                    result[game.Key] = top.Key;
            }
            return result;
        }

        // Per kind of function: the group most of his relations of that kind carry (when most of them carry one).
        private static Dictionary<string, List<string>> LearnedGroups(SetupRequest request)
        {
            Dictionary<string, List<string>> result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (IGrouping<string, SetupExistingRelation> category in request.Existing.Where(e => e.Function.Length > 0)
                         .GroupBy(e =>
                         {
                             SetupFunction function;
                             return request.Functions.TryGetValue(e.Function, out function) ? SetupImportance.Category(function) : string.Empty;
                         }, StringComparer.Ordinal))
            {
                if (category.Key.Length == 0)
                    continue;
                List<List<string>> groups = category.Select(e =>
                {
                    Relation relation;
                    return InternalDataManagement.AllRelations.TryGetValue(e.Name, out relation) && relation != null && relation.Groups != null ? relation.Groups : new List<string>();
                }).ToList();
                if (groups.Count < 3)
                    continue;
                IGrouping<string, string> top = groups.SelectMany(g => g.Distinct(StringComparer.OrdinalIgnoreCase)).GroupBy(g => g, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (top != null && top.Count() * 2 >= groups.Count)
                    result[category.Key] = new List<string> { top.Key };
            }
            return result;
        }

        // ------------------------------------------------------------------------------------------------------
        // Important functions and coverage
        // ------------------------------------------------------------------------------------------------------

        private static Dictionary<string, List<string>> FunctionsOfCommands(SetupRequest request)
        {
            Dictionary<string, List<string>> map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (request == null)
                return map;
            foreach (SetupCommand command in request.Commands.Where(c => !string.Equals(c.Status, "substitute", StringComparison.OrdinalIgnoreCase)))
            {
                string game = EngineAutoGroup.IsDcs(command.Game) ? "DCS" : command.Game;
                string key = SetupPlanner.CommandKey(game, command.Action, game == "DCS" ? command.Aircraft : game);
                List<string> list;
                if (!map.TryGetValue(key, out list))
                    map[key] = list = new List<string>();
                if (!list.Contains(command.Function))
                    list.Add(command.Function);
            }
            return map;
        }

        private static IEnumerable<string> FunctionsOf(Dictionary<string, List<string>> map, EngineExpandCommand command)
        {
            List<string> list;
            return map.TryGetValue(SetupPlanner.CommandKey(command.Game, command.Id, command.Plane), out list) ? list : Enumerable.Empty<string>();
        }

        private static string RelationFunction(SetupRequest request, string relation)
        {
            SetupExistingRelation existing = request == null ? null : request.Existing.FirstOrDefault(e => string.Equals(e.Name, relation, StringComparison.OrdinalIgnoreCase));
            return existing != null ? existing.Function : string.Empty;
        }

        private static string CategoryOf(SetupRequest request, string function)
        {
            SetupFunction known;
            return request != null && !string.IsNullOrEmpty(function) && request.Functions.TryGetValue(function, out known) ? SetupImportance.Category(known) : SetupImportance.Systems;
        }

        // One key per function, the forms of one family (gear toggle / gear up + down) as one.
        private static string FunctionKey(SetupRequest request, string function)
        {
            SetupVariantFamily family;
            if (request.Variants != null && request.Variants.BySlot.TryGetValue(function, out family))
                return "family:" + family.Id;
            SetupFunction known;
            if (request.Functions.TryGetValue(function, out known) && known.PairGroup.Length > 0)
                return "pair:" + known.PairGroup;
            return function;
        }

        // The target's important functions (flight controls, weapons, countermeasures, sensors used often): which one
        // the profile covers already and which plan lines cover it.
        private static void Important(EngineExpandPlan plan, SetupRequest request, List<string> targets, Dictionary<string, List<string>> functionsOf, Dictionary<string, string> usedBefore)
        {
            if (request == null)
                return;
            bool headTracking = EngineSetupWizard.ProfileHeadTrackingAnswer() == "yes";
            foreach (string target in targets)
            {
                string game = EngineRelationFill.GameOf(target), plane = EngineRelationFill.PlaneOf(target);
                Dictionary<string, EngineExpandFunction> byKey = new Dictionary<string, EngineExpandFunction>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> mapOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, bool> axisOf = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> folded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Func<string, string> keyOf = f =>
                {
                    string k = FunctionKey(request, f);
                    string to;
                    return folded.TryGetValue(k, out to) ? to : k;
                };
                foreach (IGrouping<string, SetupCommand> function in request.Commands.Where(c => (EngineAutoGroup.IsDcs(c.Game) ? "DCS" : c.Game) == game && string.Equals(c.Aircraft, plane, StringComparison.OrdinalIgnoreCase) &&
                                                                                               !string.Equals(c.Status, "substitute", StringComparison.OrdinalIgnoreCase))
                             .GroupBy(c => c.Function, StringComparer.OrdinalIgnoreCase))
                {
                    SetupFunction known;
                    if (!request.Functions.TryGetValue(function.Key, out known) || (headTracking && EngineSetupWizard.SkipForHeadTracking(function.Key, game)))
                        continue;
                    string frequency = function.Select(c => c.Frequency).Where(f => f.Length > 0).OrderByDescending(SetupImportance.FrequencyRank).FirstOrDefault() ?? known.Frequency;
                    if (SetupImportance.FrequencyRank(known.Frequency) > SetupImportance.FrequencyRank(frequency))
                        frequency = known.Frequency;
                    string category = SetupImportance.Category(known);
                    if (!SetupImportance.Essential(category, frequency))
                        continue;
                    string key = FunctionKey(request, function.Key);
                    EngineExpandFunction entry;
                    if (!byKey.TryGetValue(key, out entry))
                    {
                        SetupVariantFamily family;
                        entry = new EngineExpandFunction
                        {
                            Target = target,
                            Function = key,
                            Name = request.Variants != null && request.Variants.BySlot.TryGetValue(function.Key, out family) && family.Name.Length > 0 ? family.Name : known.Name,
                            Category = category
                        };
                        byKey[key] = entry;
                        axisOf[key] = known.IsAxis;
                        if (known.MapFunction.Length > 0)
                            mapOf[key] = known.MapFunction;
                    }
                    foreach (SetupCommand command in function)
                    {
                        string commandKey = SetupPlanner.CommandKey(game, command.Action, game == "DCS" ? command.Aircraft : game);
                        string owner;
                        if (usedBefore.TryGetValue(commandKey, out owner) && RelationActive(owner, game, command.Action, plane) && InputKey(owner).Length > 0)
                            entry.CoveredBefore = true;
                        foreach (EngineExpandLine line in plan.Lines.Where(l => l.Kind != "unplaced" && l.Bound && l.Commands.Any(c => SetupPlanner.CommandKey(c.Game, c.Id, c.Plane) == commandKey)))
                        {
                            if (!entry.Lines.Contains(line.Id))
                                entry.Lines.Add(line.Id);
                        }
                    }
                }
                // An axis and buttons of one function (TDC slew axis / TDC slew hat, zoom axis / zoom buttons) are one
                // important function: either covers it.
                foreach (IGrouping<string, string> map in byKey.Keys.ToList().Where(k => mapOf.ContainsKey(k)).GroupBy(k => mapOf[k], StringComparer.OrdinalIgnoreCase))
                {
                    List<string> keys = map.ToList();
                    if (keys.Count < 2 || !keys.Any(k => axisOf[k]) || keys.All(k => axisOf[k]))
                        continue;
                    string keep = keys.First(k => axisOf[k]);
                    foreach (string other in keys.Where(k => k != keep))
                    {
                        byKey[keep].CoveredBefore |= byKey[other].CoveredBefore;
                        foreach (string id in byKey[other].Lines.Where(id => !byKey[keep].Lines.Contains(id)))
                            byKey[keep].Lines.Add(id);
                        folded[other] = keep;
                        byKey.Remove(other);
                    }
                }
                // A new line of the function's key also covers it (the planner's name for a family member).
                foreach (EngineExpandLine line in plan.Lines.Where(l => l.Kind == "new" && l.Function.Length > 0 && (l.Target == target || l.Targets.Contains(target, StringComparer.OrdinalIgnoreCase))))
                {
                    EngineExpandFunction entry;
                    if (byKey.TryGetValue(keyOf(line.Function), out entry) && !entry.Lines.Contains(line.Id))
                        entry.Lines.Add(line.Id);
                }
                foreach (EngineExpandLine line in plan.Lines.Where(l => l.Kind == "unplaced" && l.Function.Length > 0 && l.Targets.Contains(target, StringComparer.OrdinalIgnoreCase)))
                {
                    EngineExpandFunction entry;
                    if (byKey.TryGetValue(keyOf(line.Function), out entry))
                        entry.NotPlaced.Add(line.Id);
                    line.Essential = entry != null && !entry.CoveredBefore && !entry.Lines.Any(id => plan.Lines.Any(l => l.Id == id && l.Selected));
                }
                // What the planner itself left out (another form of the function chosen, covered by an axis, redundant)
                // is no gap: an important function is covered, planned or listed as not placed.
                foreach (string key in byKey.Where(p => !p.Value.CoveredBefore && p.Value.Lines.Count == 0 && p.Value.NotPlaced.Count == 0).Select(p => p.Key).ToList())
                    byKey.Remove(key);
                plan.Important.AddRange(byKey.Values.OrderBy(f => f.Category, StringComparer.Ordinal).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase));
                List<EngineExpandFunction> mine = byKey.Values.ToList();
                HashSet<string> selected = new HashSet<string>(plan.Lines.Where(l => l.Selected).Select(l => l.Id), StringComparer.Ordinal);
                plan.Coverage.Add(new EngineExpandCoverage
                {
                    Target = target,
                    Title = TargetTitle(request, target),
                    ImportantTotal = mine.Count,
                    ImportantBefore = mine.Count(f => f.CoveredBefore),
                    ImportantAfter = mine.Count(f => f.CoveredBefore || f.Lines.Any(selected.Contains)),
                    Joins = plan.Lines.Count(l => l.Kind == "join" && l.Selected && l.Target == target),
                    New = plan.Lines.Count(l => l.Kind == "new" && l.Selected && (l.Target == target || l.Targets.Contains(target, StringComparer.OrdinalIgnoreCase))),
                    NotPlaced = plan.Lines.Count(l => l.Kind == "unplaced" && l.Targets.Contains(target, StringComparer.OrdinalIgnoreCase))
                });
            }
        }

        private static bool RelationActive(string relationName, string game, string id, string plane)
        {
            Relation relation;
            if (!InternalDataManagement.AllRelations.TryGetValue(relationName, out relation) || relation == null)
                return false;
            RelationItem node = (relation.NODES ?? new List<RelationItem>()).FirstOrDefault(n => n != null && string.Equals(n.ID, id, StringComparison.Ordinal) && EngineRelationSuggest.GameKey(n.Game ?? string.Empty) == game);
            if (node == null)
                return false;
            if (game != "DCS")
                return node.AIRCRAFT == null || node.AIRCRAFT.Count == 0 || node.AIRCRAFT.Values.Any(a => a);
            bool on;
            return node.AIRCRAFT != null && node.AIRCRAFT.TryGetValue(plane, out on) && on;
        }

        private static void Number(EngineExpandPlan plan)
        {
            int j = 0, n = 0, u = 0;
            foreach (EngineExpandLine line in plan.Lines)
            {
                if (line.Targets.Count == 0)
                    line.Targets.Add(line.Target);
                line.CategoryTitle = SetupImportance.CategoryTitle(line.Category);
                line.TargetTitle = PlaneLabel(line.Target);
                line.Id = line.Kind == "join" ? "j" + (++j).ToString(CultureInfo.InvariantCulture)
                    : line.Kind == "new" ? "n" + (++n).ToString(CultureInfo.InvariantCulture) : "u" + (++u).ToString(CultureInfo.InvariantCulture);
            }
            plan.Lines = plan.Lines.OrderBy(l => CategoryOrder(l.Category)).ThenBy(l => KindOrder(l.Kind)).ThenBy(l => l.Relation, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static int CategoryOrder(string category)
        {
            switch (category)
            {
                case SetupImportance.Flight: return 0;
                case SetupImportance.Weapons: return 1;
                case SetupImportance.Systems: return 2;
                case SetupImportance.Views: return 3;
                default: return 4;
            }
        }

        private static int KindOrder(string kind)
        {
            return kind == "join" ? 0 : kind == "new" ? 1 : 2;
        }

        private static void Summarize(EngineExpandPlan plan)
        {
            int joins = plan.Lines.Count(l => l.Kind == "join" && l.Selected);
            int relations = plan.Lines.Where(l => l.Kind == "join" && l.Selected).Select(l => l.Relation).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            int created = plan.Lines.Count(l => l.Kind == "new" && l.Selected);
            int unplaced = plan.Lines.Count(l => l.Kind == "unplaced");
            int important = plan.Lines.Count(l => l.Kind == "unplaced" && l.Essential);
            plan.Summary = (plan.TargetTitles.Count > 0 ? string.Join(", ", plan.TargetTitles) : string.Join(", ", plan.Targets)) + ": " +
                           relations.ToString(CultureInfo.InvariantCulture) + " of your relations " + (relations == 1 ? "gets " : "get ") + Count(joins, "action", "actions") + "; " +
                           Count(created, "new relation", "new relations") + " on free inputs; " +
                           unplaced.ToString(CultureInfo.InvariantCulture) + " not placed" + (important > 0 ? " (" + important.ToString(CultureInfo.InvariantCulture) + " important)" : string.Empty) +
                           (plan.Unresolved.Count > 0 ? "; not found: " + string.Join(", ", plan.Unresolved) : string.Empty) + ".";
        }

        private static string Count(int n, string one, string many)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        }

        private static string TargetTitle(SetupRequest request, string target)
        {
            string game = EngineRelationFill.GameOf(target), plane = EngineRelationFill.PlaneOf(target);
            SetupAircraft known;
            if (game == "DCS" && request != null && request.Aircraft.TryGetValue(plane, out known))
            {
                object name;
                if (Program.SetupAircraftChoice(known, new Dictionary<string, string>()).TryGetValue("Name", out name) && name is string text && text.Length > 0)
                    return text;
            }
            return PlaneLabel(target);
        }

        private static string PlaneLabel(string target)
        {
            string game = EngineRelationFill.GameOf(target);
            return game == "DCS" ? EngineRelationFill.PlaneOf(target) : EngineGameWords.Label(game);
        }

        // (2.7.7) An aircraft's name in texts and relation names ("F/A-18C"), a game's label for other games.
        internal static string GripLabel(string target)
        {
            string game = EngineRelationFill.GameOf(target);
            return game == "DCS" ? AircraftGrouping.DisplayName("DCS", EngineRelationFill.PlaneOf(target)) : EngineGameWords.Label(game);
        }

        internal static string InputText(string device, string input, string label, string modifier)
        {
            string name = Regex.Replace(device ?? string.Empty, @"\s*\{[0-9A-Fa-f-]+\}\s*$", string.Empty).Trim();
            string text = name + " " + JoyPro.DeviceReference.DeviceVocabulary.InputName(input ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(label))
                text += " \"" + label.Trim() + "\"";
            if (!string.IsNullOrWhiteSpace(modifier))
                text += " + " + modifier;
            return text.Trim();
        }

        // ------------------------------------------------------------------------------------------------------
        // Apply
        // ------------------------------------------------------------------------------------------------------

        public static EngineExpandApplyResult Apply(EngineExpandPlan plan, HashSet<string> skip, HashSet<string> only, bool dryRun)
        {
            EngineExpandApplyResult result = new EngineExpandApplyResult { DryRun = dryRun };
            Func<EngineExpandLine, bool> wanted = l => l.Kind != "unplaced" && (only != null ? only.Contains(l.Id) : l.Selected) && (skip == null || !skip.Contains(l.Id));
            List<EngineExpandLine> lines = plan.Lines.Where(wanted).ToList();
            result.JoinsTicked = lines.Where(l => l.Kind == "join").Select(l => l.Relation).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            result.CommandsTicked = lines.Where(l => l.Kind == "join").Sum(l => l.Commands.Count);
            result.NewTicked = lines.Count(l => l.Kind == "new");
            Snapshot snapshot = dryRun ? Snapshot.Take() : null;
            try
            {
                // (the plan placed these too: an id alone put the F-104G's thrust into the relation of a propeller control)
                if (lines.Count > 0)
                    DropAutoAdded(plan.Targets);
                Dictionary<string, string> used = UsedCommands();
                // Joins: the target's commands into his relations; name, groups, modifiers and bind stay.
                foreach (IGrouping<string, EngineExpandLine> group in lines.Where(l => l.Kind == "join").GroupBy(l => l.Relation, StringComparer.OrdinalIgnoreCase))
                {
                    Relation relation;
                    if (!InternalDataManagement.AllRelations.TryGetValue(group.Key, out relation) || relation == null)
                    {
                        result.Skipped.Add(group.Key + ": no longer in the profile");
                        continue;
                    }
                    int added = 0;
                    foreach (EngineExpandLine line in group)
                    {
                        if (relation.ISAXIS != line.IsAxis)
                        {
                            result.Skipped.Add(group.Key + ": it is " + (relation.ISAXIS ? "an axis" : "a button") + " now");
                            break;
                        }
                        foreach (EngineExpandCommand command in line.Commands)
                        {
                            string key = SetupPlanner.CommandKey(command.Game, command.Id, command.Plane);
                            string owner;
                            if (used.TryGetValue(key, out owner) && !string.Equals(owner, relation.NAME, StringComparison.OrdinalIgnoreCase))
                            {
                                result.Skipped.Add(command.Title + " (" + PlaneLabel(line.Target) + ") stays in '" + owner + "'");
                                continue;
                            }
                            bool ok = command.Game == "DCS" ? relation.AddNode(command.Id, "DCS", relation.ISAXIS, command.Plane) : relation.AddNode(command.Id, command.Game, relation.ISAXIS);
                            if (ok)
                            {
                                used[key] = relation.NAME;
                                added++;
                            }
                        }
                    }
                    if (added > 0)
                    {
                        result.Joined++;
                        result.CommandsAdded += added;
                    }
                }
                // New relations: the Setup wizard's apply (binds, modifiers, the id-meaning guard), his groups.
                List<EngineExpandLine> created = lines.Where(l => l.Kind == "new").ToList();
                if (created.Count > 0)
                {
                    SetupPlan setupPlan = new SetupPlan();
                    foreach (EngineExpandLine line in created)
                    {
                        if (InternalDataManagement.AllRelations.ContainsKey(line.Relation))
                        {
                            result.Skipped.Add(line.Relation + ": a relation of this name exists now");
                            continue;
                        }
                        setupPlan.Relations.Add(new SetupPlanRelation
                        {
                            Name = line.Relation, Function = line.Function, Category = line.Category, IsAxis = line.IsAxis,
                            Device = line.Device, Input = line.Input, Modifier = line.Modifier, Control = line.Control, Label = line.Label, Phase = line.Phase ?? string.Empty,
                            Nodes = line.Commands.Select(c => new SetupNode { Game = c.Game, Action = c.Id, Aircraft = c.Game == "DCS" ? c.Plane : c.Game }).ToList(),
                            Aircraft = line.Targets.Select(EngineRelationFill.PlaneOf).ToList(),
                            Overlap = line.Overlap.Count > 0 ? line.Overlap.ToList() : line.Targets.Select(EngineRelationFill.PlaneOf).ToList()
                        });
                    }
                    foreach (EngineExpandModifier modifier in plan.Modifiers.Where(m => setupPlan.Relations.Any(r => r.Modifier == m.Name)))
                        setupPlan.Modifiers.Add(new SetupPlanModifier { Name = modifier.Name, Device = modifier.Device, Input = modifier.Input, Switch = modifier.Switch, Existing = modifier.Existing, Phase = modifier.Phase ?? string.Empty });
                    EngineSetupWizard.ApplyResult applied = EngineSetupWizard.Apply(setupPlan, false, false);
                    result.Problems.AddRange(applied.Problems);
                    result.Skipped.AddRange(applied.Skipped);
                    result.Created = applied.Created;
                    result.Bound = applied.Bound;
                    result.ModifiersAdded = applied.ModifiersAdded;
                    foreach (EngineExpandLine line in created)
                    {
                        Relation relation;
                        if (InternalDataManagement.AllRelations.TryGetValue(line.Relation, out relation) && relation != null && setupPlan.Relations.Any(r => r.Name == line.Relation))
                            relation.Groups = line.Groups.ToList();
                    }
                }
                // (2.7.7) the grips the user named for these aircraft
                bool grips = false;
                foreach (string answer in dryRun ? new List<string>() : plan.GripAnswers ?? new List<string>())
                {
                    int split = answer.LastIndexOf('=');
                    string device, aircraft;
                    if (split > 0 && EngineAircraftGrips.TrySplit(answer.Substring(0, split), out device, out aircraft) && EngineAircraftGrips.Set(device, aircraft, answer.Substring(split + 1)))
                        grips = true;
                }
                result.Changed = result.CommandsAdded > 0 || result.Created > 0 || grips;
                result.Note = "Expand to " + string.Join(", ", plan.TargetTitles.Count > 0 ? plan.TargetTitles : plan.Targets) + ": " +
                              result.Joined.ToString(CultureInfo.InvariantCulture) + " relations joined, " + result.Created.ToString(CultureInfo.InvariantCulture) + " new";
            }
            finally
            {
                if (snapshot != null)
                    snapshot.Restore();
            }
            return result;
        }

        // ------------------------------------------------------------------------------------------------------
        // Text
        // ------------------------------------------------------------------------------------------------------

        public static string ToText(EngineExpandPlan plan)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Expand: " + plan.Summary);
            foreach (EngineExpandCoverage c in plan.Coverage)
                sb.AppendLine("Coverage " + c.Title + ": important functions " + c.ImportantBefore + " -> " + c.ImportantAfter + " of " + c.ImportantTotal);
            foreach (string style in plan.Style)
                sb.AppendLine("Your style: " + style);
            foreach (IGrouping<string, EngineExpandLine> category in plan.Lines.GroupBy(l => l.CategoryTitle))
            {
                sb.AppendLine("== " + category.Key);
                foreach (EngineExpandLine line in category)
                {
                    string commands = string.Join(", ", line.Commands.Select(c => c.Title + " [" + c.Id + "]").Take(3));
                    string box = line.Kind == "unplaced" ? "   " : line.Selected ? "[x]" : "[ ]";
                    if (line.Kind == "join")
                        sb.AppendLine("  " + box + " " + line.Id + " joins \"" + line.Relation + "\"" + (line.Bound ? " (" + line.InputText + ")" : " (unbound)") + ": " + line.TargetTitle + " " + commands + " | " + line.Why);
                    else if (line.Kind == "new")
                        sb.AppendLine("  " + box + " " + line.Id + " new relation \"" + line.Relation + "\" on " + line.InputText + ": " + line.TargetTitle + " " + commands + " | " + line.Why);
                    else
                        sb.AppendLine("      " + line.Id + " not placed: " + line.Relation + (line.Essential ? " (important)" : string.Empty) + " | " + line.Why);
                }
            }
            if (plan.LeftToYou.Count > 0)
                sb.AppendLine("Left to you (a different function per aircraft): " + string.Join(", ", plan.LeftToYou.Take(20)));
            foreach (string note in plan.Notes)
                sb.AppendLine("Note: " + note);
            foreach (string warning in plan.Warnings.Distinct())
                sb.AppendLine("Warning: " + warning);
            return sb.ToString();
        }

        // ------------------------------------------------------------------------------------------------------
        // The profile in memory, taken back after the plan
        // ------------------------------------------------------------------------------------------------------

        private sealed class Snapshot
        {
            private Dictionary<string, Relation> relations;
            private Dictionary<string, Bind> binds;
            private Dictionary<string, Modifier> modifiers;
            private readonly Dictionary<Relation, List<RelationItem>> nodes = new Dictionary<Relation, List<RelationItem>>();
            private readonly Dictionary<RelationItem, Dictionary<string, bool>> ticks = new Dictionary<RelationItem, Dictionary<string, bool>>();
            private readonly Dictionary<RelationItem, List<string>> autoAdded = new Dictionary<RelationItem, List<string>>();
            private readonly Dictionary<Relation, List<string>> groups = new Dictionary<Relation, List<string>>();
            private readonly Dictionary<Relation, Bind> relationBinds = new Dictionary<Relation, Bind>();

            public static Snapshot Take()
            {
                Snapshot s = new Snapshot
                {
                    relations = new Dictionary<string, Relation>(InternalDataManagement.AllRelations),
                    binds = new Dictionary<string, Bind>(InternalDataManagement.AllBinds),
                    modifiers = new Dictionary<string, Modifier>(InternalDataManagement.AllModifiers)
                };
                foreach (Relation relation in s.relations.Values.Where(r => r != null))
                {
                    s.nodes[relation] = relation.NODES == null ? null : relation.NODES.ToList();
                    s.groups[relation] = relation.Groups == null ? null : relation.Groups.ToList();
                    s.relationBinds[relation] = relation.bind;
                    foreach (RelationItem node in relation.NODES ?? new List<RelationItem>())
                    {
                        if (node == null || s.ticks.ContainsKey(node))
                            continue;
                        s.ticks[node] = node.AIRCRAFT == null ? null : new Dictionary<string, bool>(node.AIRCRAFT);
                        s.autoAdded[node] = node.AutoAdded == null ? null : new List<string>(node.AutoAdded);
                    }
                }
                return s;
            }

            public void Restore()
            {
                InternalDataManagement.AllRelations.Clear();
                foreach (KeyValuePair<string, Relation> pair in relations)
                    InternalDataManagement.AllRelations[pair.Key] = pair.Value;
                InternalDataManagement.AllBinds.Clear();
                foreach (KeyValuePair<string, Bind> pair in binds)
                    InternalDataManagement.AllBinds[pair.Key] = pair.Value;
                InternalDataManagement.AllModifiers.Clear();
                foreach (KeyValuePair<string, Modifier> pair in modifiers)
                    InternalDataManagement.AllModifiers[pair.Key] = pair.Value;
                foreach (KeyValuePair<Relation, List<RelationItem>> pair in nodes)
                    pair.Key.NODES = pair.Value;
                foreach (KeyValuePair<Relation, List<string>> pair in groups)
                    pair.Key.Groups = pair.Value;
                foreach (KeyValuePair<Relation, Bind> pair in relationBinds)
                    pair.Key.bind = pair.Value;
                foreach (KeyValuePair<RelationItem, Dictionary<string, bool>> pair in ticks)
                    pair.Key.AIRCRAFT = pair.Value;
                foreach (KeyValuePair<RelationItem, List<string>> pair in autoAdded)
                    pair.Key.AutoAdded = pair.Value;
                foreach (Relation relation in relations.Values.Where(r => r != null))
                    relation.RecalculateElementCount();
            }
        }
    }

    // ---- the plan (JSON: relations expand --out-plan, read back by --apply --plan-file) ----

    public sealed class EngineExpandCommand
    {
        public string Game { get; set; }
        public string Id { get; set; }
        public string Plane { get; set; }
        public string Title { get; set; }

        public EngineExpandCommand()
        {
            Game = Id = Plane = Title = string.Empty;
        }
    }

    public sealed class EngineExpandLine
    {
        public string Id { get; set; }
        // join (an action into one of your relations), new (a new relation on a free input), unplaced (no free input)
        public string Kind { get; set; }
        public string Category { get; set; }
        public string CategoryTitle { get; set; }
        public string Target { get; set; }
        public string TargetTitle { get; set; }
        public List<string> Targets { get; set; }
        public string Relation { get; set; }
        public bool IsAxis { get; set; }
        public bool Bound { get; set; }
        public string Device { get; set; }
        public string Input { get; set; }
        public string Modifier { get; set; }
        public string Control { get; set; }
        public string Label { get; set; }
        // The planner's combat phase of a new relation (a2a / a2g; a mode switch layer of the other phase may share its input).
        public string Phase { get; set; }
        public string InputText { get; set; }
        public string Function { get; set; }
        public string FunctionName { get; set; }
        public List<EngineExpandCommand> Commands { get; set; }
        public string Why { get; set; }
        // catalog: rules, AI or both (Fill); name (a relation of this name); planner (a new relation)
        public string Source { get; set; }
        public string Confidence { get; set; }
        public int Score { get; set; }
        public bool Selected { get; set; }
        public bool Essential { get; set; }
        // A join left unticked because the relation's input already does this other relation in the target.
        public string Conflict { get; set; }
        public List<string> Groups { get; set; }
        public List<string> Overlap { get; set; }

        public EngineExpandLine()
        {
            Id = Kind = Category = CategoryTitle = Target = TargetTitle = Relation = Device = Input = Modifier = Control = Label = Phase = InputText = Function = FunctionName = Why = Source = Confidence = Conflict = string.Empty;
            Targets = new List<string>();
            Commands = new List<EngineExpandCommand>();
            Groups = new List<string>();
            Overlap = new List<string>();
        }
    }

    public sealed class EngineExpandFunction
    {
        public string Target { get; set; }
        public string Function { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public bool CoveredBefore { get; set; }
        // The plan lines that cover it (it is covered when one of them is ticked).
        public List<string> Lines { get; set; }
        // The "not placed" lines of it.
        public List<string> NotPlaced { get; set; }

        public EngineExpandFunction()
        {
            Target = Function = Name = Category = string.Empty;
            Lines = new List<string>();
            NotPlaced = new List<string>();
        }
    }

    public sealed class EngineExpandCoverage
    {
        public string Target { get; set; }
        public string Title { get; set; }
        public int ImportantTotal { get; set; }
        public int ImportantBefore { get; set; }
        public int ImportantAfter { get; set; }
        public int Joins { get; set; }
        public int New { get; set; }
        public int NotPlaced { get; set; }

        public EngineExpandCoverage()
        {
            Target = Title = string.Empty;
        }
    }

    public sealed class EngineExpandModifier
    {
        public string Name { get; set; }
        public string Device { get; set; }
        public string Input { get; set; }
        public bool Switch { get; set; }
        public bool Existing { get; set; }
        // A mode switch position's combat phase (a2a / a2g): Apply checks the plan with it like the planner did.
        public string Phase { get; set; }

        public EngineExpandModifier()
        {
            Name = Device = Input = Phase = string.Empty;
        }
    }

    public sealed class EngineExpandPlan
    {
        public int Version { get; set; }
        public string Summary { get; set; }
        public List<string> Targets { get; set; }
        public List<string> TargetTitles { get; set; }
        public List<string> Unresolved { get; set; }
        public List<EngineExpandLine> Lines { get; set; }
        public List<EngineExpandFunction> Important { get; set; }
        public List<EngineExpandCoverage> Coverage { get; set; }
        public List<EngineExpandModifier> Modifiers { get; set; }
        // What JoyPro learned from the profile and used (modifiers, same function same control, devices per kind).
        public List<string> Style { get; set; }
        // Relations without one function (each aircraft uses the button for its own): never joined, left to you.
        public List<string> LeftToYou { get; set; }
        public List<string> Notes { get; set; }
        public List<string> Warnings { get; set; }
        // (2.7.7) The grips the user named for aircraft when asked ("<device>@<aircraft>=<grip>", EngineAircraftGrips):
        // Apply keeps them in the profile.
        public List<string> GripAnswers { get; set; }

        public EngineExpandPlan()
        {
            Version = 1;
            Summary = string.Empty;
            Targets = new List<string>();
            TargetTitles = new List<string>();
            Unresolved = new List<string>();
            Lines = new List<EngineExpandLine>();
            Important = new List<EngineExpandFunction>();
            Coverage = new List<EngineExpandCoverage>();
            Modifiers = new List<EngineExpandModifier>();
            Style = new List<string>();
            LeftToYou = new List<string>();
            Notes = new List<string>();
            Warnings = new List<string>();
            GripAnswers = new List<string>();
        }
    }

    public sealed class EngineExpandApplyResult
    {
        public bool DryRun { get; set; }
        public bool Changed { get; set; }
        public int Joined { get; set; }
        public int CommandsAdded { get; set; }
        public int Created { get; set; }
        // What was ticked: relations to join, actions to add, new relations (applied = ticked unless Skipped says why).
        public int JoinsTicked { get; set; }
        public int CommandsTicked { get; set; }
        public int NewTicked { get; set; }
        public int Bound { get; set; }
        public int ModifiersAdded { get; set; }
        public string Note { get; set; }
        public List<string> Skipped { get; set; }
        public List<string> Problems { get; set; }

        public EngineExpandApplyResult()
        {
            Note = string.Empty;
            Skipped = new List<string>();
            Problems = new List<string>();
        }
    }

    public sealed class EngineExpandTarget
    {
        public string Key { get; set; }
        public string Game { get; set; }
        public string Name { get; set; }
        public string Module { get; set; }
        public string ClassTitle { get; set; }
        public string Parent { get; set; }
        public bool Seat { get; set; }
        public bool PseudoSeat { get; set; }
        public bool Installed { get; set; }
        public int ProfileActions { get; set; }
        public bool New { get; set; }
    }

    public sealed class EngineExpandTargets
    {
        public List<EngineExpandTarget> Targets { get; set; }
        // "GAME|key" of installed modules / games the profile has nothing of (the Start page card).
        public List<string> NewTargets { get; set; }
        // Installed modules whose commands are not in the command list yet (refresh it: dcs refresh id).
        public List<EngineExpandTarget> NotRead { get; set; }
        public List<string> Warnings { get; set; }
        // With --known: what is new for the automatic expand (null without it).
        public EngineAutoExpandCheck AutoExpand { get; set; }

        public EngineExpandTargets()
        {
            Targets = new List<EngineExpandTarget>();
            NewTargets = new List<string>();
            NotRead = new List<EngineExpandTarget>();
            Warnings = new List<string>();
        }
    }

    internal static partial class Program
    {
        internal static Dictionary<string, string> InstalledDcsModulesForExpand(List<string> warnings)
        {
            return InstalledDcsModules(warnings);
        }

        // The device without its instance id (a profile from another PC has other GUIDs for the same product).
        internal static string DeviceProduct(string device)
        {
            return Regex.Replace(device ?? string.Empty, @"\s*\{[0-9A-Fa-f-]+\}\s*$", string.Empty).Trim();
        }

        private static int RelationExpandCommand(List<string> command, string outPath, bool textOutput)
        {
            List<string> args = command.Skip(1).ToList();
            List<string> warnings = new List<string>();
            if (args.Count > 0 && string.Equals(args[0], "auto", StringComparison.OrdinalIgnoreCase))
            {
                args.RemoveAt(0);
                return RelationExpandAutoCommand(args, outPath, textOutput);
            }
            if (args.Count > 0 && string.Equals(args[0], "targets", StringComparison.OrdinalIgnoreCase))
            {
                args.RemoveAt(0);
                // --known <file>: also what is new against the automatic expand's file (EngineAutoExpand.Check).
                string known = PopOptionValue(args, "--known");
                if (args.Count > 0)
                    return Fail("Unknown relations expand targets argument(s): " + string.Join(" ", args));
                EngineExpandTargets targets = EngineRelationExpand.Targets(warnings);
                if (!string.IsNullOrWhiteSpace(known))
                    targets.AutoExpand = EngineAutoExpand.Check(targets, NormalizePath(known), targets.Warnings);
                if (textOutput)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("Expand targets: " + targets.Targets.Count.ToString(CultureInfo.InvariantCulture));
                    foreach (EngineExpandTarget t in targets.Targets)
                        sb.AppendLine("  - " + t.Game + "|" + t.Key + " | " + t.Name + " | " + t.ClassTitle + " | in profile: " + t.ProfileActions.ToString(CultureInfo.InvariantCulture) + (t.Installed ? " | installed" : string.Empty) + (t.New ? " | NEW" : string.Empty));
                    sb.AppendLine("New: " + (targets.NewTargets.Count > 0 ? string.Join(", ", targets.NewTargets) : "none"));
                    if (targets.AutoExpand != null)
                        sb.AppendLine("Automatic expand: " + (targets.AutoExpand.Baseline ? "baseline written" : targets.AutoExpand.Changes.Count == 0 ? "nothing new"
                            : string.Join(", ", targets.AutoExpand.Changes.Select(c => c.Target + " (" + c.Kind + ", " + c.Count.ToString(CultureInfo.InvariantCulture) + ")"))));
                    if (targets.NotRead.Count > 0)
                        sb.AppendLine("Installed, commands not read yet (refresh the command list): " + string.Join(", ", targets.NotRead.Select(t => t.Name)));
                    EmitPayload(sb.ToString(), outPath);
                }
                else
                {
                    EmitPayload(EngineSerialization.ToJson(targets), outPath);
                }
                return 0;
            }
            if (PopFlag(args, "--apply"))
            {
                string file = PopOptionValue(args, "--plan-file") ?? PopOptionValue(args, "--plan");
                bool dryRun = PopFlag(args, "--dry-run");
                HashSet<string> skip = new HashSet<string>(PopOptionValues(args, "--skip").SelectMany(v => v.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)).Select(v => v.Trim()), StringComparer.OrdinalIgnoreCase);
                List<string> onlyRaw = PopOptionValues(args, "--only");
                HashSet<string> only = onlyRaw.Count == 0 ? null : new HashSet<string>(onlyRaw.SelectMany(v => v.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)).Select(v => v.Trim()), StringComparer.OrdinalIgnoreCase);
                if (args.Count > 0)
                    return Fail("Unknown relations expand --apply argument(s): " + string.Join(" ", args));
                if (string.IsNullOrWhiteSpace(file) || !File.Exists(NormalizePath(file)))
                    return Fail("relations expand --apply needs --plan-file <plan.json> (from relations expand --target ... --out-plan).");
                EngineExpandPlan plan;
                try
                {
                    plan = EngineSerialization.FromJson<EngineExpandPlan>(File.ReadAllText(NormalizePath(file), Encoding.UTF8));
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is IOException)
                {
                    return Fail("The expand plan could not be read: " + ex.Message);
                }
                if (plan == null || plan.Lines == null)
                    return Fail("The expand plan has no lines.");
                EngineExpandApplyResult result = EngineRelationExpand.Apply(plan, skip, only, dryRun);
                if (result.Problems.Count > 0 && result.Created == 0 && !dryRun)
                    return Fail("The plan puts functions of the same aircraft on one input:" + Environment.NewLine + string.Join(Environment.NewLine, result.Problems.Select(p => "  - " + p)));
                if (!dryRun && result.Changed)
                {
                    InternalDataManagement.ResyncBindsToMods();
                    InternalDataManagement.ResyncRelations();
                    InternalDataManagement.RecalcFigures();
                    EngineProfileHistory.Note = result.Note;
                }
                else
                {
                    CommandChangedNothing = true;
                }
                if (textOutput)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("Expand Apply");
                    sb.AppendLine("Dry Run: " + dryRun);
                    sb.AppendLine("Relations Joined: " + result.Joined.ToString(CultureInfo.InvariantCulture) + " of " + result.JoinsTicked.ToString(CultureInfo.InvariantCulture) + " ticked");
                    sb.AppendLine("Actions Added: " + result.CommandsAdded.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("Relations Created: " + result.Created.ToString(CultureInfo.InvariantCulture) + " of " + result.NewTicked.ToString(CultureInfo.InvariantCulture) + " ticked");
                    sb.AppendLine("Binds Set: " + result.Bound.ToString(CultureInfo.InvariantCulture));
                    sb.AppendLine("Modifiers Added: " + result.ModifiersAdded.ToString(CultureInfo.InvariantCulture));
                    foreach (string skipped in result.Skipped.Take(50))
                        sb.AppendLine("Skipped: " + skipped);
                    foreach (string problem in result.Problems)
                        sb.AppendLine("Problem: " + problem);
                    EmitPayload(sb.ToString(), outPath);
                }
                else
                {
                    EmitPayload(EngineSerialization.ToJson(result), outPath);
                }
                return 0;
            }

            EngineRelationExpand.Options options = new EngineRelationExpand.Options();
            options.Targets.AddRange(PopOptionValues(args, "--target"));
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
            string placement = PopOptionValue(args, "--placement");
            if (placement != null)
            {
                double parsed;
                if (!EngineSetupWizard.TryPlacement(placement, out parsed))
                    return Fail("--placement takes same-button, real-aircraft or 0..1 (or 0..100 %).");
                options.Placement = parsed;
            }
            PopFlag(args, "--plan");
            string save = PopOptionValue(args, "--out-plan");
            string error = ParseSetupDeviceChoices(args, out options.Choices);
            if (error != null)
                return Fail(error);
            // The rest: targets given without --target ("relations expand FA-18C_hornet").
            options.Targets.AddRange(args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)));
            List<string> unknown = args.Where(a => a.StartsWith("--", StringComparison.Ordinal)).ToList();
            if (unknown.Count > 0)
                return Fail("Unknown relations expand argument(s): " + string.Join(" ", unknown));
            if (options.Targets.Count == 0)
                return Fail("relations expand needs --target <aircraft or game> (e.g. --target DCS:FA-18C_hornet, --target FalconBMS); relations expand targets lists them.");
            EngineExpandPlan planned = EngineRelationExpand.Plan(options, warnings);
            if (planned.Targets.Count == 0)
                return Fail(planned.Summary);
            planned.Warnings.AddRange(warnings.Where(w => !planned.Warnings.Contains(w)).Take(10));
            CommandChangedNothing = true;
            if (!string.IsNullOrWhiteSpace(save))
            {
                string target = NormalizePath(save);
                string directory = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                File.WriteAllText(target, EngineSerialization.ToJson(planned), new UTF8Encoding(false));
            }
            EmitPayload(textOutput ? EngineRelationExpand.ToText(planned) : EngineSerialization.ToJson(planned), outPath);
            return 0;
        }
    }
}
