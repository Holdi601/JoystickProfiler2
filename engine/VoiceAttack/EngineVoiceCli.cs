using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using JoyPro.DeviceReference;
using JoyPro.Engine.Games;

namespace JoyPro.Engine
{
    // engine voice ... (docs/voice-commands.md): voice commands for VoiceAttack from the relations of the profile.
    internal static partial class Program
    {
        private const string VoiceUsage = "voice list|suggest|add|set|remove|export|read|move-button";

        internal static bool IsVoiceMutating(List<string> command)
        {
            string action = command.Count == 0 ? "list" : command[0].Trim().ToLowerInvariant();
            return action == "add" || action == "set" || action == "remove" || action == "export" || action == "move-button" ||
                   action == "read" && command.Any(c => string.Equals(c, "--take", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "--take-all", StringComparison.OrdinalIgnoreCase));
        }

        public sealed class VoiceChangeResult
        {
            public int Changed { get; set; }
            public List<string> Notes { get; set; }
            public List<string> Failed { get; set; }
            public List<EngineVoiceRow> Rows { get; set; }

            public VoiceChangeResult()
            {
                Notes = new List<string>();
                Failed = new List<string>();
                Rows = new List<EngineVoiceRow>();
            }
        }

        // What voice add --from <file> reads: the rows of the GUI's list, with the phrase and the key the user wants.
        public sealed class EngineVoiceRow
        {
            public string Relation { get; set; }
            public string Phrase { get; set; }
            // DirectInput names (RightControl+G), or KeysText as the lists show it (Right Ctrl + G).
            public string Keys { get; set; }
            public string KeysText { get; set; }
            // Takes the voice command away again (its added key too).
            public bool Remove { get; set; }
        }

        public sealed class VoiceMoveResult
        {
            public string From { get; set; }
            public string To { get; set; }
            public List<EngineVoice.ExportFile> Files { get; set; }
            public List<string> Phrases { get; set; }
            public List<string> Notes { get; set; }
            public List<string> NextSteps { get; set; }

            public VoiceMoveResult()
            {
                Files = new List<EngineVoice.ExportFile>();
                Phrases = new List<string>();
                Notes = new List<string>();
                NextSteps = new List<string>();
            }
        }

        private static int RunVoice(List<string> command, string outPath, bool textOutput)
        {
            bool named = command.Count > 0 && !command[0].StartsWith("--", StringComparison.Ordinal);
            string action = named ? command[0].Trim().ToLowerInvariant() : "list";
            List<string> args = command.Skip(named ? 1 : 0).ToList();
            if (!new[] { "list", "suggest", "add", "set", "remove", "export", "read", "move-button" }.Contains(action))
                return Fail("Unknown voice action: " + action + ". Usage: " + VoiceUsage);
            CommandChangedNothing = true;
            string gameText = PopOptionValue(args, "--game"), planeText = PopOptionValue(args, "--plane") ?? PopOptionValue(args, "--aircraft"), game = null;
            if (gameText != null)
            {
                game = VoiceGames.Resolve(gameText);
                if (game.Length == 0)
                    return Fail("Unknown game: " + gameText);
            }
            string plane = null;
            if (planeText != null && action != "move-button")
            {
                if (game == null)
                    return Fail("--plane needs --game.");
                plane = planeText.Trim() == "*" ? string.Empty : planeText.Trim();
                string known = EngineVoice.PlanesOf(game).FirstOrDefault(p => EngineVoice.Same(p, plane));
                if (plane.Length > 0 && known == null && action != "list" && action != "remove" && action != "export" && action != "read")
                    return Fail("No relation of the profile has an action for '" + plane + "' in " + VoiceGames.Name(game) + ".");
                plane = known ?? plane;
            }
            Dictionary<int, string> joysticks;
            string error = PopJoysticks(args, out joysticks);
            if (error.Length > 0)
                return Fail(error);
            switch (action)
            {
                case "list":
                    return args.Count > 0 ? VoiceUnknown(args) : EmitVoice(EngineVoice.List(game, plane), outPath, textOutput);
                case "suggest":
                {
                    List<string> only = PopOptionValues(args, "--relation");
                    if (args.Count > 0)
                        return VoiceUnknown(args);
                    return game == null ? Fail("voice suggest needs --game <game>.") : EmitVoice(EngineVoice.Suggest(game, plane ?? string.Empty, only.Count == 0 ? null : only), outPath, textOutput);
                }
                case "add":
                    return RunVoiceAdd(args, game, plane ?? string.Empty, outPath, textOutput);
                case "set":
                    return RunVoiceSet(args, game, plane ?? string.Empty, outPath, textOutput);
                case "remove":
                    return RunVoiceRemove(args, game, plane, outPath, textOutput);
                case "export":
                {
                    string file = PopOptionValue(args, "--file");
                    bool changed = PopFlag(args, "--changed");
                    if (args.Count > 0)
                        return VoiceUnknown(args);
                    List<EngineVoice.Entry> entries = EngineVoice.Load();
                    EngineVoice.ExportResult result = new EngineVoice.ExportResult();
                    error = EngineVoice.Export(entries, game, plane, file, changed, joysticks, result);
                    if (error.Length > 0)
                        return Fail(error);
                    error = RememberJoysticks(joysticks);
                    if (error.Length > 0)
                        result.Notes.Add(error);
                    EngineVoice.Save(entries);
                    CommandChangedNothing = false;
                    EmitPayload(textOutput ? VoiceText(result) : EngineSerialization.ToJson(result), outPath);
                    return 0;
                }
                case "read":
                    return RunVoiceRead(args, game, plane, joysticks, outPath, textOutput);
                default:
                    return RunVoiceMoveButton(args, joysticks, outPath, textOutput);
            }
        }

        private static int VoiceUnknown(List<string> args)
        {
            return Fail("Unknown voice argument(s): " + string.Join(" ", args) + ". Usage: " + VoiceUsage);
        }

        private static string PopJoysticks(List<string> args, out Dictionary<int, string> joysticks)
        {
            joysticks = new Dictionary<int, string>();
            foreach (string item in PopOptionValues(args, "--joystick"))
            {
                int split = item.IndexOf('='), number;
                if (split < 1 || !int.TryParse(item.Substring(0, split).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 1 || number > VoiceAttackFile.MaxJoysticks)
                    return "--joystick needs <number>=<device>, for example --joystick 1=\"VKB Gladiator\".";
                string error, device = ResolveReservedDevice(item.Substring(split + 1).Trim(), out error);
                if (device.Length == 0)
                    return error;
                joysticks[number] = device;
            }
            return string.Empty;
        }

        // The numbers the user named are asked only once (the same list as for the reserved inputs).
        private static string RememberJoysticks(Dictionary<int, string> joysticks)
        {
            if (joysticks.Count == 0)
                return string.Empty;
            return EngineReservedInputs.Update(items => false, new List<string>(), store =>
            {
                foreach (KeyValuePair<int, string> joystick in joysticks)
                {
                    foreach (string other in store.VoiceAttackJoysticks.Where(j => EngineAircraftGrips.SameDevice(j.Value, joystick.Value)).Select(j => j.Key).ToList())
                        store.VoiceAttackJoysticks.Remove(other);
                    store.VoiceAttackJoysticks[joystick.Key.ToString(CultureInfo.InvariantCulture)] = joystick.Value;
                }
            });
        }

        private static string VoiceRelation(string token, out string name)
        {
            name = InternalDataManagement.AllRelations.Keys.FirstOrDefault(k => string.Equals(k, token.Trim(), StringComparison.OrdinalIgnoreCase));
            return name == null ? "There is no relation '" + token + "'." : string.Empty;
        }

        // engine voice add --game <g> [--plane <p>] (--relation <r>... | --all | --from <rows.json>) [--add-keys]
        private static int RunVoiceAdd(List<string> args, string game, string plane, string outPath, bool textOutput)
        {
            List<string> relations = PopOptionValues(args, "--relation");
            string from = PopOptionValue(args, "--from");
            bool all = PopFlag(args, "--all"), addKeys = PopFlag(args, "--add-keys") | PopFlag(args, "--add-key");
            if (args.Count > 0)
                return VoiceUnknown(args);
            if (game == null || (relations.Count > 0 ? 1 : 0) + (from != null ? 1 : 0) + (all ? 1 : 0) != 1)
                return Fail("voice add needs --game <game> and --relation <relation> (several times), --from <file.json> or --all.");
            List<EngineVoiceRow> rows;
            if (from != null)
            {
                try
                {
                    rows = EngineSerialization.FromJson<List<EngineVoiceRow>>(File.ReadAllText(from)) ?? new List<EngineVoiceRow>();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException || ex is FormatException)
                {
                    return Fail("The list could not be read (" + from + "): " + ex.Message);
                }
            }
            else
                rows = (all ? EngineVoice.Suggest(game, plane).Rows.Where(r => r.Id.Length == 0).Select(r => r.Relation) : relations).Select(r => new EngineVoiceRow { Relation = r }).ToList();
            List<EngineVoice.Entry> entries = EngineVoice.Load();
            EngineVoice.KeyBook book = new EngineVoice.KeyBook(game, plane, entries);
            VoiceChangeResult result = new VoiceChangeResult();
            if (book.Missing.Length > 0)
                result.Notes.Add(book.Missing);
            foreach (EngineVoiceRow row in rows.Where(r => r != null && !string.IsNullOrWhiteSpace(r.Relation)))
            {
                string name, problem = VoiceRelation(row.Relation, out name);
                List<string> notes = new List<string>();
                if (problem.Length == 0 && row.Remove)
                {
                    EngineVoice.Entry gone = entries.FirstOrDefault(e => e.Is(name, game, plane));
                    if (gone == null)
                        continue;
                    RemoveVoice(entries, new List<EngineVoice.Entry> { gone }, true, result);
                    result.Changed++;
                    continue;
                }
                if (problem.Length == 0 && !string.IsNullOrWhiteSpace(row.KeysText) && (row.Keys = VoiceKeys.FromShown(row.KeysText)).Length == 0)
                    problem = "'" + row.KeysText.Trim() + "' is no key JoyPro knows. Examples: G, Right Ctrl + G, F5.";
                if (problem.Length == 0)
                    problem = EngineVoice.Set(entries, name, game, plane, string.IsNullOrWhiteSpace(row.Phrase) ? null : row.Phrase, string.IsNullOrWhiteSpace(row.Keys) ? null : row.Keys, addKeys, null, null, null, notes, book);
                if (problem.Length > 0)
                {
                    result.Failed.Add(row.Relation + ": " + problem);
                    continue;
                }
                result.Changed++;
                result.Notes.AddRange(notes.Select(n => name + ": " + n));
                EngineVoice.Entry entry = entries.First(e => e.Is(name, game, plane));
                result.Rows.Add(new EngineVoiceRow { Relation = name, Phrase = entry.Phrase, Keys = entry.Keys });
            }
            if (result.Changed == 0)
                return Fail(result.Failed.Count == 0 ? "There is no relation without a voice command here." : string.Join(Environment.NewLine, result.Failed));
            return SaveVoice(entries, result, outPath, textOutput);
        }

        private static int SaveVoice(List<EngineVoice.Entry> entries, VoiceChangeResult result, string outPath, bool textOutput)
        {
            EngineVoice.Save(entries);
            CommandChangedNothing = false;
            EmitPayload(textOutput ? VoiceText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }

        // engine voice set <relation> --game <g> [--plane <p>] [--phrase <t>] [--key <keys|auto>] [--add-key] [--hold <s>] [--button <dev>§<input> | --no-button]
        private static int RunVoiceSet(List<string> args, string game, string plane, string outPath, bool textOutput)
        {
            string phrase = PopOptionValue(args, "--phrase"), key = PopOptionValue(args, "--key"), hold = PopOptionValue(args, "--hold"), button = PopOptionValue(args, "--button"), relation = PopOptionValue(args, "--relation");
            bool noButton = PopFlag(args, "--no-button"), addKey = PopFlag(args, "--add-key") | PopFlag(args, "--add-keys"), again = PopFlag(args, "--from-joypro");
            if (relation == null && args.Count > 0 && !args[0].StartsWith("--", StringComparison.Ordinal))
            {
                relation = args[0];
                args.RemoveAt(0);
            }
            if (args.Count > 0)
                return VoiceUnknown(args);
            if (relation == null || game == null || button != null && noButton)
                return Fail("voice set needs <relation> and --game <game>.");
            string name, problem = VoiceRelation(relation, out name), device = null, input = noButton ? string.Empty : null;
            if (problem.Length > 0)
                return Fail(problem);
            double seconds = 0;
            if (hold != null && !double.TryParse(hold.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds))
                return Fail("--hold needs a number of seconds, for example 0.5.");
            if (button != null && (problem = VoiceButton(button, out device, out input)).Length > 0)
                return Fail(problem);
            List<EngineVoice.Entry> entries = EngineVoice.Load();
            VoiceChangeResult result = new VoiceChangeResult { Changed = 1 };
            EngineVoice.Entry before = entries.FirstOrDefault(e => e.Is(name, game, plane));
            if (key != null && key.Trim().Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                key = null;
                if (before != null)
                {
                    // (a new choice, as if the command was new, keeping its place and mark)
                    entries.Remove(before);
                    phrase = phrase ?? before.Phrase;
                }
            }
            string oldDevice = before == null ? string.Empty : before.Device, oldInput = before == null ? string.Empty : before.Input;
            bool rebuilt = before != null && !entries.Contains(before);
            problem = EngineVoice.Set(entries, name, game, plane, phrase, key, addKey, hold == null ? (rebuilt ? before.Seconds : (double?)null) : seconds, device, input, result.Notes);
            if (problem.Length > 0)
                return Fail(problem);
            EngineVoice.Entry entry = entries.First(e => e.Is(name, game, plane));
            if (rebuilt)
            {
                entry.Id = before.Id;
                entry.Sent = before.Sent;
                entry.Own = before.Own;
                entry.Added = entry.Added || before.Added && entry.Keys == before.Keys;
                if (input == null)
                {
                    entry.Device = before.Device;
                    entry.Input = before.Input;
                }
            }
            if (again)
                entry.Own = false;
            if (oldInput.Length > 0 && (entry.Input != oldInput || !EngineAircraftGrips.SameDevice(entry.Device, oldDevice)))
                result.Notes.Add(EngineReservedInputs.Words(oldDevice, oldInput) + " stays reserved for VoiceAttack until you remove it from the reserved inputs: VoiceAttack listens to it until you import the new file.");
            result.Rows.Add(new EngineVoiceRow { Relation = name, Phrase = entry.Phrase, Keys = entry.Keys });
            return SaveVoice(entries, result, outPath, textOutput);
        }

        // "<device>§<input>"
        private static string VoiceButton(string text, out string device, out string input)
        {
            device = input = string.Empty;
            int split = text.LastIndexOf('§');
            string error = string.Empty;
            if (split > 0)
            {
                device = ResolveReservedDevice(text.Substring(0, split).Trim(), out error);
                input = EngineReservedInputs.Normalize(text.Substring(split + 1));
            }
            if (error.Length > 0)
                return error;
            JoyInput button;
            return device.Length == 0 || input.Length == 0 || !GameInputTokens.TryParse(input, out button) || button.Kind != JoyInputKind.Button || button.Index >= 128
                ? "A button is <device>§<input>, for example \"VKB Gladiator§JOY_BTN5\". Hats and axes do not work here."
                : string.Empty;
        }

        // engine voice remove (<relation> | --all) [--game <g>] [--plane <p>] [--remove-key]
        private static int RunVoiceRemove(List<string> args, string game, string plane, string outPath, bool textOutput)
        {
            List<string> relations = PopOptionValues(args, "--relation");
            bool all = PopFlag(args, "--all"), removeKey = PopFlag(args, "--remove-key");
            relations.AddRange(args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)));
            args.RemoveAll(a => !a.StartsWith("--", StringComparison.Ordinal));
            if (args.Count > 0)
                return VoiceUnknown(args);
            if (all == relations.Count > 0)
                return Fail("voice remove needs <relation> or --all.");
            List<EngineVoice.Entry> entries = EngineVoice.Load();
            List<EngineVoice.Entry> gone = entries.Where(e => (game == null || EngineVoice.Same(e.Game, game)) && (plane == null || EngineVoice.Same(e.Plane, plane)) && (all || relations.Contains(e.Relation, StringComparer.OrdinalIgnoreCase))).ToList();
            if (gone.Count == 0)
                return Fail("There is no such voice command.");
            VoiceChangeResult result = new VoiceChangeResult { Changed = gone.Count };
            RemoveVoice(entries, gone, removeKey, result);
            return SaveVoice(entries, result, outPath, textOutput);
        }

        private static void RemoveVoice(List<EngineVoice.Entry> entries, List<EngineVoice.Entry> gone, bool removeKey, VoiceChangeResult result)
        {
            entries.RemoveAll(gone.Contains);
            foreach (EngineVoice.Entry entry in gone)
            {
                result.Rows.Add(new EngineVoiceRow { Relation = entry.Relation, Phrase = entry.Phrase, Keys = entry.Keys });
                if (removeKey && entry.Added && entry.Source == EngineVoice.FromProfile && !entries.Any(e => EngineVoice.Same(e.Relation, entry.Relation)))
                    EngineVoice.RemoveKeyBind(entry.Relation, EngineVoice.CurrentKeys(entry));
                if (entry.Input.Length > 0)
                    result.Notes.Add(EngineReservedInputs.Words(entry.Device, entry.Input) + " stays reserved for VoiceAttack until you remove it from the reserved inputs.");
            }
            if (gone.Any(e => e.Sent != null))
                result.Notes.Add("In VoiceAttack the removed commands stay until you delete them there.");
        }

        // engine voice read [--file <f>] [--game <g>] [--plane <p>] [--va-profile <name>] [--take <key>[=<relation>]]... [--take-all]
        private static int RunVoiceRead(List<string> args, string game, string plane, Dictionary<int, string> joysticks, string outPath, bool textOutput)
        {
            string file = PopOptionValue(args, "--file"), profile = PopOptionValue(args, "--va-profile");
            List<string> take = new List<string>();
            Dictionary<string, string> relationsFor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in PopOptionValues(args, "--take"))
            {
                int split = item.IndexOf('=');
                string key = (split < 0 ? item : item.Substring(0, split)).Trim();
                take.Add(key);
                if (split < 0)
                    continue;
                string name, problem = VoiceRelation(item.Substring(split + 1), out name);
                if (problem.Length > 0)
                    return Fail(problem);
                relationsFor[key] = name;
            }
            if (PopFlag(args, "--take-all"))
                take.Add("*");
            if (args.Count > 0)
                return VoiceUnknown(args);
            List<EngineVoice.Entry> entries = EngineVoice.Load();
            EngineVoice.ReadResult result = EngineVoice.Read(entries, file, game, plane, profile, joysticks, take, relationsFor);
            if (take.Count > 0 && result.Error.Length > 0)
                return Fail(result.Error);
            string missing = take.FirstOrDefault(t => t != "*" && !result.Taken.Contains(t));
            if (missing != null && result.Taken.Count == 0)
            {
                EngineVoice.Change change = result.Changes.FirstOrDefault(c => c.Key == missing);
                return Fail("This cannot be taken over: " + (change == null ? missing + " (read VoiceAttack again, it has changed since)" : change.Note.Length > 0 ? change.Note : missing));
            }
            if (take.Count > 0)
            {
                string error = RememberJoysticks(joysticks);
                if (error.Length > 0)
                    result.Warnings.Add(error);
            }
            if (result.Taken.Count > 0)
            {
                EngineVoice.Save(entries);
                CommandChangedNothing = false;
            }
            EmitPayload(textOutput ? VoiceText(result) : EngineSerialization.ToJson(result), outPath);
            return result.Error.Length > 0 ? 1 : 0;
        }

        // engine voice move-button --from <dev>§<input> --to <dev>§<input> [--file <vap or dat>] [--folder <folder>]
        private static int RunVoiceMoveButton(List<string> args, Dictionary<int, string> chosen, string outPath, bool textOutput)
        {
            string from = PopOptionValue(args, "--from"), to = PopOptionValue(args, "--to"), file = PopOptionValue(args, "--file"), folder = PopOptionValue(args, "--folder") ?? EngineVoice.DefaultFolder();
            if (args.Count > 0)
                return VoiceUnknown(args);
            if (from == null || to == null)
                return Fail("voice move-button needs --from <device>§<input> and --to <device>§<input>.");
            string oldDevice, oldInput, newDevice, newInput, problem = VoiceButton(from, out oldDevice, out oldInput);
            if (problem.Length == 0)
                problem = VoiceButton(to, out newDevice, out newInput);
            else
                newDevice = newInput = string.Empty;
            if (problem.Length > 0)
                return Fail(problem);
            if (oldInput == newInput && EngineAircraftGrips.SameDevice(oldDevice, newDevice))
                return Fail("The two buttons are the same.");
            file = file ?? VoiceAttackFile.DefaultPath();
            if (!File.Exists(file))
                return Fail("VoiceAttack's commands were not found on this PC (" + file + "). Choose a .vap file or VoiceAttack.dat.");
            Dictionary<int, string> joysticks = EngineVoice.Joysticks(chosen);
            int oldNumber = EngineVoice.NumberOf(joysticks, oldDevice), newNumber = EngineVoice.NumberOf(joysticks, newDevice);
            if (oldNumber == 0 || newNumber == 0)
                return Fail("JoyPro does not know which joystick number " + EngineVoice.NameOfDevice(oldNumber == 0 ? oldDevice : newDevice) + " has in VoiceAttack. Name it with --joystick <number>=<device>.");
            JoyInput oldButton, newButton;
            GameInputTokens.TryParse(oldInput, out oldButton);
            GameInputTokens.TryParse(newInput, out newButton);
            VoiceMoveResult result = new VoiceMoveResult { From = EngineReservedInputs.Words(oldDevice, oldInput), To = EngineReservedInputs.Words(newDevice, newInput) };
            // The button may start something else in VoiceAttack already.
            List<string> there;
            List<VoiceAttackFile.MovedFile> moved;
            try
            {
                there = VoiceAttackContents.Read(file).Commands.Where(c => c.ButtonOn && (c.Joystick == newNumber && c.Button == newButton.Index || c.Joystick2 == newNumber && c.Button2 == newButton.Index)).Select(c => EngineReservedImport.CleanAction(c.Phrase)).ToList();
                moved = VoiceAttackFile.MoveButtons(file, (joystick, button) => joystick == oldNumber && button == oldButton.Index ? Tuple.Create(newNumber, newButton.Index) : null);
            }
            catch (Exception ex) when (ex is FormatException)
            {
                JoyPro.Logging.JoyProLog.Warn("Voice", "VoiceAttack's file was not read: " + ex.Message);
                return Fail("JoyPro cannot read this file: it is damaged, or no VoiceAttack profile.");
            }
            if (moved.Count == 0)
                return Fail("No command in VoiceAttack listens to " + result.From + ".");
            if (there.Count > 0)
                result.Notes.Add(result.To + " already starts in VoiceAttack: " + string.Join(", ", there) + ".");
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (VoiceAttackFile.MovedFile item in moved)
            {
                string name = EngineVoice.SafeFileName(EngineReservedImport.CleanAction(item.Profile) + " - moved button"), path = Path.Combine(folder, name + ".vap");
                for (int n = 2; !used.Add(path); n++)
                    path = Path.Combine(folder, name + " " + n.ToString(CultureInfo.InvariantCulture) + ".vap");
                problem = EngineVoice.WriteProblem(path);
                if (problem.Length > 0)
                    return Fail(problem);
                EngineVoice.WriteFile(path, item.Bytes);
                result.Files.Add(new EngineVoice.ExportFile { Name = item.Profile, File = Path.GetFullPath(path), Commands = item.Commands.Count });
                result.Phrases.AddRange(item.Commands.Select(EngineReservedImport.CleanAction));
            }
            problem = RememberJoysticks(chosen);
            if (problem.Length > 0)
                result.Notes.Add(problem);
            string program = EngineReservedImport.VoiceAttack, action = EngineReservedImport.Together(result.Phrases);
            problem = EngineReservedInputs.Update(items =>
            {
                items.RemoveAll(i => i.Input == oldInput && EngineAircraftGrips.SameDevice(i.Device, oldDevice) && string.Equals(i.Program, program, StringComparison.OrdinalIgnoreCase));
                EngineReservedInputs.Item other = items.FirstOrDefault(i => i.Input == newInput && EngineAircraftGrips.SameDevice(i.Device, newDevice) && !string.Equals(i.Program, program, StringComparison.OrdinalIgnoreCase));
                if (other == null)
                    EngineReservedInputs.Set(items, newDevice, newInput, program, action);
                else
                    result.Notes.Add(result.To + " is reserved for " + EngineReservedInputs.ForText(other.Program) + " already.");
                return true;
            }, result.Notes);
            if (problem.Length > 0)
                result.Notes.Add(problem);
            // (JoyPro's own commands on that button: the file just written has them)
            List<EngineVoice.Entry> entries = EngineVoice.Load();
            bool own = false;
            foreach (EngineVoice.Entry entry in entries.Where(e => e.Input == oldInput && EngineAircraftGrips.SameDevice(e.Device, oldDevice)))
            {
                entry.Device = newDevice;
                entry.Input = newInput;
                if (entry.Sent != null && !string.IsNullOrEmpty(entry.Sent.Input))
                {
                    entry.Sent.Device = newDevice;
                    entry.Sent.Input = newInput;
                }
                own = true;
            }
            if (own)
            {
                EngineVoice.Save(entries);
                CommandChangedNothing = false;
            }
            result.NextSteps.AddRange(EngineVoice.ImportSteps().Take(2));
            EmitPayload(textOutput ? VoiceText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }

        // ---- text ----

        private static int EmitVoice(EngineVoice.ListResult result, string outPath, bool textOutput)
        {
            EmitPayload(textOutput ? VoiceText(result) : EngineSerialization.ToJson(result), outPath);
            return 0;
        }

        private static void VoiceLines(StringBuilder sb, string head, IEnumerable<string> lines)
        {
            foreach (string line in lines)
                sb.AppendLine(head + line);
        }

        private static string VoiceText(EngineVoice.ListResult result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Voice commands: " + result.Commands.ToString(CultureInfo.InvariantCulture));
            foreach (EngineVoice.Row row in result.Rows)
                sb.AppendLine((row.Id.Length > 0 ? "[x] " : "[ ] ") + row.Category + " | " + row.Relation + " | \"" + row.Phrase + "\" | " + (row.KeysText.Length > 0 ? row.KeysText : "no key") +
                              (row.KeySource == EngineVoice.FreeKey ? " (free key, would be added)" : row.KeySource == EngineVoice.FromGame ? " (key of the game)" : string.Empty) +
                              (row.InputName.Length > 0 ? " | " + row.DeviceName + " " + row.InputName : string.Empty) + (row.OwnInVoiceAttack ? " | your own steps in VoiceAttack" : string.Empty) +
                              (row.Id.Length > 0 && row.Pending ? " | not in a file yet" : string.Empty) + (row.Note.Length > 0 ? " | " + row.Note : string.Empty));
            VoiceLines(sb, "Note: ", result.Notes.Concat(result.Warnings));
            return sb.ToString().TrimEnd();
        }

        private static string VoiceText(VoiceChangeResult result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Changed: " + result.Changed.ToString(CultureInfo.InvariantCulture));
            foreach (EngineVoiceRow row in result.Rows)
                sb.AppendLine("  - " + row.Relation + " | \"" + row.Phrase + "\" | " + VoiceKeys.Show(row.Keys));
            VoiceLines(sb, "Not added: ", result.Failed);
            VoiceLines(sb, "Note: ", result.Notes);
            return sb.ToString().TrimEnd();
        }

        private static string VoiceText(EngineVoice.ExportResult result)
        {
            StringBuilder sb = new StringBuilder();
            foreach (EngineVoice.ExportFile file in result.Files)
                sb.AppendLine("Written: " + file.File + " (" + file.Commands.ToString(CultureInfo.InvariantCulture) + " commands)");
            VoiceLines(sb, "Left out: ", result.LeftOut);
            VoiceLines(sb, "Note: ", result.Notes);
            VoiceLines(sb, "Next: ", result.NextSteps);
            return sb.ToString().TrimEnd();
        }

        private static string VoiceText(VoiceMoveResult result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(result.From + " -> " + result.To + ": " + string.Join(", ", result.Phrases));
            foreach (EngineVoice.ExportFile file in result.Files)
                sb.AppendLine("Written: " + file.File + " (" + file.Commands.ToString(CultureInfo.InvariantCulture) + " commands)");
            VoiceLines(sb, "Note: ", result.Notes);
            VoiceLines(sb, "Next: ", result.NextSteps);
            return sb.ToString().TrimEnd();
        }

        private static string VoiceText(EngineVoice.ReadResult result)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("VoiceAttack: " + (result.Error.Length > 0 ? result.Error : result.File));
            if (result.Found)
                sb.AppendLine("From JoyPro: " + result.OwnCommands.ToString(CultureInfo.InvariantCulture) + ", other: " + result.OtherCommands.ToString(CultureInfo.InvariantCulture) + ", unchanged: " + result.Unchanged.ToString(CultureInfo.InvariantCulture));
            foreach (EngineVoice.Change change in result.Changes)
                sb.AppendLine("  - " + change.Phrase + " | " + change.What + " | JoyPro: " + change.InJoyPro + " | VoiceAttack: " + change.InVoiceAttack + (change.CanTake ? " | --take \"" + change.Key + "\"" : string.Empty) + (change.Note.Length > 0 ? " | " + change.Note : string.Empty));
            VoiceLines(sb, "Taken over: ", result.Taken);
            VoiceLines(sb, "Note: ", result.Warnings);
            return sb.ToString().TrimEnd();
        }
    }
}
