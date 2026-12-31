using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace JoyPro.Engine
{
    internal static partial class Program
    {
        private static readonly HashSet<string> DuplicatesMutatingFlags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "--keep", "--off", "--keep-both", "--ignore", "--forget-kept", "--apply", "--apply-suggested", "--changes"
        };

        // relations duplicates: the actions of aircraft that more than one relation has switched on (the game gets them on
        // each input), as cards per relation pair with a suggestion and its confidence (EngineRelationDuplicates).
        //   [--keys "game|id|plane;..."] or [--node game:id --plane p1|p2]   the actions a fix is about
        //   --keep <relation> | --off | --ignore                             one card's fix (one undo step); --ignore (formerly
        //                                                                    --keep-both, still read) hides the warning until
        //                                                                    one more relation gets the action
        //   --forget-kept [--keys k;k]                                       show these ignored warnings again (without keys:
        //                                                                    every ignored warning, also the conflicts')
        //   --list-kept                                                      only the ignored ones (the app's ignored list)
        //   --rule suggested|name|first|device:<kind>|relation:<words> [--min-confidence N] [--apply]
        //   --instruction "<words>" [--llm off|auto|on] [--apply]           a fix for many in words (phrase rules, local AI model)
        //   --apply-suggested [--min-confidence N]                          = --rule suggested --apply
        //   --changes "game|id|plane=>relation;...=>-"                      a preview's ticked changes exactly as shown
        //   --include-kept, --no-history, --evaluate <truth.pr0file>        listing and calibration
        // A fix (and --forget-kept) also drops ignored entries whose action is on in one relation only now.
        private static int RelationDuplicatesCommand(List<string> command, string outPath, bool textOutput)
        {
            List<string> args = command.Skip(1).ToList();
            bool applySuggested = PopFlag(args, "--apply-suggested");
            bool apply = PopFlag(args, "--apply") || applySuggested;
            bool offEverywhere = PopFlag(args, "--off");
            bool keepBoth = PopFlag(args, "--keep-both");
            keepBoth = PopFlag(args, "--ignore") || keepBoth;
            bool forgetKept = PopFlag(args, "--forget-kept");
            bool noHistory = PopFlag(args, "--no-history");
            bool includeKept = PopFlag(args, "--include-kept");
            bool listKept = PopFlag(args, "--list-kept");
            bool keysOnly = PopFlag(args, "--keys-only");
            string keep = PopOptionValue(args, "--keep");
            string nodeOption = PopOptionValue(args, "--node");
            string planeOption = PopOptionValue(args, "--plane");
            string keysOption = PopOptionValue(args, "--keys");
            string rule = PopOptionValue(args, "--rule");
            string instruction = PopOptionValue(args, "--instruction");
            string llm = (PopOptionValue(args, "--llm") ?? "auto").Trim().ToLowerInvariant();
            string minText = PopOptionValue(args, "--min-confidence");
            string evaluate = PopOptionValue(args, "--evaluate");
            string changesOption = PopOptionValue(args, "--changes");
            if (args.Count > 0)
                return Fail("Unknown relations duplicates argument(s): " + string.Join(" ", args) +
                            ". Usage: relations duplicates [--keys k;k | --node game:id --plane p1|p2] [--keep <relation> | --off | --ignore] [--rule <rule> | --instruction \"...\"] [--min-confidence N] [--apply] [--forget-kept] [--include-kept | --list-kept]");
            if (new[] { keep != null, offEverywhere, keepBoth }.Count(b => b) > 1)
                return Fail("relations duplicates: --keep, --off and --ignore exclude each other.");
            if (!EngineNlGroup.LlmModes.Contains(llm))
                return Fail("Invalid --llm value: " + llm + ". Use " + string.Join(", ", EngineNlGroup.LlmModes) + ".");
            int minConfidence = 0;
            if (minText != null && !int.TryParse(minText, NumberStyles.Integer, CultureInfo.InvariantCulture, out minConfidence))
                return Fail("--min-confidence needs a number from 0 to 100.");
            if (applySuggested && rule == null && instruction == null)
                rule = "suggested";
            if (rule != null && instruction != null)
                return Fail("relations duplicates: --rule and --instruction exclude each other.");
            if (rule != null && !IsDuplicateRule(rule))
                return Fail("Unknown rule '" + rule + "'. Use suggested, name, first, device:<stick|throttle|panel|pedals|collective> or relation:<words>.");

            EngineRelationDuplicates.UseHistory = !noHistory;
            HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in (keysOption ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                keys.Add(key.Trim());
            if (!string.IsNullOrWhiteSpace(nodeOption))
            {
                string spec = nodeOption.Trim();
                int colon = spec.IndexOf(':');
                if (colon <= 0 || string.IsNullOrWhiteSpace(planeOption))
                    return Fail("--node needs game:id and --plane <aircraft>.");
                foreach (string plane in planeOption.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                    keys.Add(EngineRelationDuplicates.KeyOf(spec.Substring(0, colon), spec.Substring(colon + 1), plane.Trim()));
            }

            EngineDuplicatesResult result = new EngineDuplicatesResult();
            if (keysOnly)
            {
                List<string> found = EngineRelationDuplicates.FindKeys();
                result.Count = found.Count;
                result.Duplicates = found.Select(k => new EngineDuplicateAction { Key = k }).ToList();
                EmitPayload(textOutput ? string.Join(Environment.NewLine, found) : EngineSerialization.ToJson(result), outPath);
                return 0;
            }
            List<EngineDuplicateAction> all = EngineRelationDuplicates.Find(includeKept: true);
            List<EngineDuplicateAction> open = all.Where(d => !d.Kept).ToList();
            if (evaluate != null)
            {
                string truthPath = NormalizePath(evaluate);
                if (!File.Exists(truthPath))
                    return Fail("--evaluate needs a profile with the right answers: " + evaluate);
                Pr0file truth = InternalDataManagement.ReadProfileBytes(File.ReadAllBytes(truthPath));
                List<string> wrong = new List<string>();
                result.Evaluation = EngineRelationDuplicates.Evaluate(open, truth, wrong);
                result.Warnings.AddRange(wrong.OrderByDescending(w => w, StringComparer.Ordinal).Take(300));
                result.Count = open.Count;
                EmitPayload(textOutput ? EngineRelationDuplicates.ToText(result) : EngineSerialization.ToJson(result), outPath);
                return 0;
            }

            bool changedProfile = false;
            if (keep != null || offEverywhere || keepBoth)
            {
                if (keys.Count == 0)
                    return Fail("relations duplicates --keep/--off/--ignore needs the actions: --keys \"game|id|aircraft;...\" or --node game:id --plane <aircraft>.");
                List<EngineDuplicateAction> targets = all.Where(d => keys.Contains(d.Key)).ToList();
                if (targets.Count == 0)
                    return Fail("Those actions are on in one relation only (nothing to resolve).");
                string relationName = null;
                if (keep != null)
                {
                    List<string> candidates;
                    if (!TryResolveRelationName(keep, out relationName, out candidates))
                        return FailResolution("relation", keep, candidates);
                    EngineDuplicateAction without = targets.FirstOrDefault(t => !t.Places.Any(p => string.Equals(p.Relation, relationName, StringComparison.OrdinalIgnoreCase)));
                    if (without != null)
                        return Fail("Relation '" + relationName + "' does not have '" + without.Title + "' of " + without.Plane + " switched on.");
                }
                if (keepBoth)
                {
                    EngineRelationDuplicates.KeepBoth(targets);
                }
                else
                {
                    foreach (EngineDuplicateAction target in targets)
                        result.SwitchedOff += EngineRelationDuplicates.KeepOnly(target.Game, target.Id, target.Plane, relationName).Count;
                }
                result.Resolved += targets.Count;
                changedProfile = true;
                if (string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                    EngineProfileHistory.Note = keepBoth ? "Keeping actions in several relations" : relationName != null ? "Keeping actions in '" + relationName + "' only" : "Switching actions off in every relation";
            }
            // The changes of a preview exactly as shown (the ticked ones): "key=>relation" or "key=>-" (off in all).
            if (changesOption != null)
            {
                foreach (string item in changesOption.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int arrow = item.IndexOf("=>", StringComparison.Ordinal);
                    if (arrow <= 0)
                        return Fail("--changes needs \"game|id|aircraft=>relation;...\" (=>- switches it off in all).");
                    string key = item.Substring(0, arrow).Trim();
                    string target = item.Substring(arrow + 2).Trim();
                    EngineDuplicateAction duplicate = all.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.OrdinalIgnoreCase));
                    if (duplicate == null)
                    {
                        result.Warnings.Add("Not on in several relations any more: " + key);
                        continue;
                    }
                    string keepIn = target == "-" ? null : duplicate.Places.Select(p => p.Relation).FirstOrDefault(r => string.Equals(r, target, StringComparison.OrdinalIgnoreCase));
                    if (target != "-" && keepIn == null)
                        return Fail("Relation '" + target + "' does not have '" + duplicate.Title + "' of " + duplicate.Plane + " switched on.");
                    result.SwitchedOff += EngineRelationDuplicates.KeepOnly(duplicate.Game, duplicate.Id, duplicate.Plane, keepIn).Count;
                    result.Resolved++;
                }
                result.Applied = true;
                changedProfile = changedProfile || result.Resolved > 0;
                if (result.Resolved > 0 && string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                    EngineProfileHistory.Note = "Resolving " + result.Resolved.ToString(CultureInfo.InvariantCulture) + " actions on in several relations";
            }
            // "Show again": the ignored warnings of these actions (keys), or every ignored warning.
            if (forgetKept)
            {
                if (keys.Count > 0)
                {
                    result.Resolved += EngineIgnoredWarnings.Forget(new[] { string.Empty }, keys);
                }
                else
                {
                    result.Resolved += InternalDataManagement.KeptDuplicates == null ? 0 : InternalDataManagement.KeptDuplicates.Count;
                    InternalDataManagement.KeptDuplicates = new List<string>();
                }
                changedProfile = true;
                if (string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                    EngineProfileHistory.Note = "Showing ignored warnings again";
            }
            if (rule != null || instruction != null)
            {
                EngineRelationDuplicates.Understanding understanding = null;
                if (instruction != null)
                {
                    understanding = EngineRelationDuplicates.ReadInstruction(instruction);
                    EngineRelationDuplicates.AskModel(understanding, llm, (InternalDataManagement.AllRelations ?? new Dictionary<string, Relation>()).Keys.ToList(), result.Warnings);
                    result.Instruction = instruction;
                    result.Understood = understanding.Rules.Select(r => r.Text).ToList();
                    result.NotUnderstood = understanding.NotUnderstood.ToList();
                    result.Method = understanding.Method;
                }
                result.Rule = instruction != null ? "instruction" : rule.Trim();
                foreach (EngineDuplicateAction duplicate in open.Where(d => keys.Count == 0 || keys.Contains(d.Key)))
                {
                    EngineDuplicateChange change = understanding != null
                        ? EngineRelationDuplicates.ProposeByInstruction(duplicate, understanding)
                        : EngineRelationDuplicates.Propose(duplicate, rule, minConfidence);
                    if (change != null)
                        result.Changes.Add(change);
                }
                if (apply)
                {
                    foreach (EngineDuplicateChange change in result.Changes)
                    {
                        result.SwitchedOff += EngineRelationDuplicates.KeepOnly(change.Game, change.Id, change.Plane, change.Off ? null : change.Keep).Count;
                        result.Resolved++;
                    }
                    result.Applied = true;
                    changedProfile = changedProfile || result.Changes.Count > 0;
                    if (result.Changes.Count > 0 && string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                        EngineProfileHistory.Note = "Resolving " + result.Changes.Count.ToString(CultureInfo.InvariantCulture) + " actions on in several relations (" + result.Rule + ")";
                }
            }
            if (changedProfile)
            {
                InternalDataManagement.ResyncRelations();
                EngineIgnoredWarnings.Prune();
                all = EngineRelationDuplicates.Find(includeKept: true);
            }
            result.Duplicates = all.Where(d => listKept ? d.Kept : includeKept || !d.Kept).ToList();
            result.Groups = EngineRelationDuplicates.Group(result.Duplicates);
            result.KeptCount = all.Count(d => d.Kept);
            result.Count = all.Count(d => !d.Kept);
            result.WithSuggestion = all.Count(d => !d.Kept && (d.Suggested.Length > 0 || d.SuggestOff));
            EmitPayload(textOutput ? EngineRelationDuplicates.ToText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }

        private static readonly HashSet<string> ConflictsMutatingFlags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "--keep", "--keep-action", "--off", "--keep-both", "--ignore", "--remove-actions", "--forget-kept"
        };

        // relations conflicts: the check's errors in detail (EngineCheckConflicts) - inputs bound in several relations that
        // have an action of the same aircraft on, and relations with two actions of one aircraft on - with the actions'
        // titles (unknown ones marked) and the validate line each stands for.
        //   --keys "k;k"                   the conflicts a fix is about (their Key; for --remove-actions "game|id|plane")
        //   --keep <relation>              an input conflict's aircraft stays on only in this relation (off in the others)
        //   --keep-action <id>             a relation's two actions: only this one stays on for the aircraft
        //   --off                          switched off in every relation of the conflict (all actions of a relation)
        //   --ignore                       all stay; the check does not name them again until one more relation (action)
        //                                  joins (kept in the profile; formerly --keep-both, still read)
        //   --remove-actions               takes these actions of these aircraft out of every relation (unknown ones)
        //   --forget-kept                  shows these ignored conflicts again (--keys), without keys every ignored conflict
        //   --include-kept                 lists the ignored ones too; --list-kept only them
        // A fix (and --forget-kept) also drops ignored entries whose conflict is not there any more.
        private static int RelationConflictsCommand(List<string> command, string outPath, bool textOutput)
        {
            List<string> args = command.Skip(1).ToList();
            bool offEverywhere = PopFlag(args, "--off");
            bool keepBoth = PopFlag(args, "--keep-both");
            keepBoth = PopFlag(args, "--ignore") || keepBoth;
            bool removeActions = PopFlag(args, "--remove-actions");
            bool includeKept = PopFlag(args, "--include-kept");
            bool listKept = PopFlag(args, "--list-kept");
            bool forgetKept = PopFlag(args, "--forget-kept");
            string keep = PopOptionValue(args, "--keep");
            string keepAction = PopOptionValue(args, "--keep-action");
            string keysOption = PopOptionValue(args, "--keys");
            if (args.Count > 0)
                return Fail("Unknown relations conflicts argument(s): " + string.Join(" ", args) +
                            ". Usage: relations conflicts [--keys k;k] [--keep <relation> | --keep-action <id> | --off | --ignore | --remove-actions | --forget-kept] [--include-kept | --list-kept]");
            if (new[] { keep != null, keepAction != null, offEverywhere, keepBoth, removeActions, forgetKept }.Count(b => b) > 1)
                return Fail("relations conflicts: --keep, --keep-action, --off, --ignore, --remove-actions and --forget-kept exclude each other.");
            HashSet<string> keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in (keysOption ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                keys.Add(key.Trim());

            EngineConflictsResult result = new EngineConflictsResult();
            bool fix = keep != null || keepAction != null || offEverywhere || keepBoth || removeActions;
            if (fix)
            {
                if (keys.Count == 0)
                    return Fail("relations conflicts: a fix needs the conflicts: --keys \"k;k\" (the Key of each, or game|id|aircraft for --remove-actions).");
                if (removeActions)
                {
                    result.Changed = EngineCheckConflicts.RemoveActions(keys);
                    if (string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                        EngineProfileHistory.Note = "Removing unknown actions";
                }
                else
                {
                    List<EngineInputConflict> inputs = EngineCheckConflicts.InputConflicts(includeKept: true, withTitles: false).Where(c => keys.Contains(c.Key)).ToList();
                    List<EngineActionConflict> actions = EngineCheckConflicts.ActionConflicts(includeKept: true, withTitles: false).Where(c => keys.Contains(c.Key)).ToList();
                    // (a reserved input: only ignored here - the bind moves with binds move or the reservation goes)
                    List<EngineReservedInputs.Use> reserved = keepBoth ? EngineReservedInputs.Uses(includeKept: true).Where(u => keys.Contains(u.Key)).ToList() : new List<EngineReservedInputs.Use>();
                    if (inputs.Count == 0 && actions.Count == 0 && reserved.Count == 0)
                        return Fail("Those conflicts are not there any more (nothing to resolve).");
                    string relationName = null;
                    if (keep != null)
                    {
                        List<string> candidates;
                        if (!TryResolveRelationName(keep, out relationName, out candidates))
                            return FailResolution("relation", keep, candidates);
                        EngineInputConflict without = inputs.FirstOrDefault(c => !c.Sides.Any(s => string.Equals(s.Relation, relationName, StringComparison.OrdinalIgnoreCase)));
                        if (without != null || inputs.Count == 0)
                            return Fail("Relation '" + relationName + "' is not one of the relations of these conflicts.");
                    }
                    if (keepAction != null && (actions.Count == 0 || actions.Any(c => !c.Actions.Any(a => string.Equals(a.Id, keepAction.Trim(), StringComparison.OrdinalIgnoreCase)))))
                        return Fail("The action '" + keepAction + "' is not one of the actions of these conflicts.");
                    if (keepBoth)
                        result.Changed = EngineCheckConflicts.KeepBoth(inputs, actions) + reserved.Count(u => EngineIgnoredWarnings.Add(EngineIgnoredWarnings.ReservedPrefix, u.Key, u.Members()));
                    else if (keepAction != null)
                        result.Changed = actions.Sum(c => EngineCheckConflicts.KeepAction(c, keepAction.Trim()));
                    else
                        result.Changed = inputs.Sum(c => EngineCheckConflicts.KeepOnly(c, relationName)) + actions.Sum(c => offEverywhere ? EngineCheckConflicts.KeepAction(c, null) : 0);
                    if (string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                        EngineProfileHistory.Note = keepBoth ? (inputs.Count + actions.Count == 0 ? "Ignoring a warning" : "Keeping both binds") : relationName != null ? "Keeping the input in '" + relationName + "' only"
                            : keepAction != null ? "Keeping one action on the input" : "Switching the conflicting actions off";
                }
                if (result.Changed > 0)
                    InternalDataManagement.ResyncRelations();
                EngineIgnoredWarnings.Prune();
            }
            // "Show again": the ignored conflicts of these keys, or every ignored conflict (one undo step).
            if (forgetKept)
            {
                result.Changed = EngineIgnoredWarnings.Forget(new[] { EngineIgnoredWarnings.InputPrefix, EngineIgnoredWarnings.ActionPrefix, EngineIgnoredWarnings.ReservedPrefix }, keys.Count > 0 ? keys : null);
                EngineIgnoredWarnings.Prune();
                if (string.IsNullOrWhiteSpace(EngineProfileHistory.Note))
                    EngineProfileHistory.Note = "Showing ignored warnings again";
            }
            List<EngineInputConflict> allInputs = EngineCheckConflicts.InputConflicts(includeKept: true, withTitles: true);
            List<EngineActionConflict> allActions = EngineCheckConflicts.ActionConflicts(includeKept: true, withTitles: true);
            result.InputConflicts = allInputs.Where(c => listKept ? c.Kept : includeKept || !c.Kept).ToList();
            result.ActionConflicts = allActions.Where(c => listKept ? c.Kept : includeKept || !c.Kept).ToList();
            List<EngineReservedInputs.Use> allReserved = EngineReservedInputs.Uses(includeKept: true, warnings: result.Warnings);
            result.ReservedInputs = allReserved.Where(u => listKept ? u.Kept : includeKept || !u.Kept).ToList();
            result.KeptCount = allInputs.Count(c => c.Kept) + allActions.Count(c => c.Kept) + allReserved.Count(u => u.Kept);
            result.PlaneNames = result.InputConflicts.Select(c => c.Game + "\u0001" + c.Plane).Concat(result.ActionConflicts.Select(c => c.Game + "\u0001" + c.Plane))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(k => k.Split('\u0001'))
                .Where(p => string.Equals(p[0], "DCS", StringComparison.OrdinalIgnoreCase))
                .Select(p => EngineRelationDuplicates.PlaneNameOf(p[0], p[1]))
                .ToList();
            EmitPayload(textOutput ? EngineCheckConflicts.ToText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }

        private static bool IsDuplicateRule(string rule)
        {
            string r = (rule ?? string.Empty).Trim().ToLowerInvariant();
            return r == "suggested" || r == "name" || r == "first" ||
                   (r.StartsWith("device:", StringComparison.Ordinal) && r.Length > "device:".Length) ||
                   (r.StartsWith("relation:", StringComparison.Ordinal) && r.Length > "relation:".Length);
        }
    }
}
