using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyPro.Engine
{
    // Modifiers that name the same device and key under several names (JoyPro 1's "KeyboardLeftAlt" on LeftAlt next to
    // DCS's "LAlt" on LAlt) become one: the user's own name wins over DCS's built-in names, those over the DirectInput
    // names importers give (LeftAlt); then the name more binds use, then the first in order. Every bind keeps its modifier under that name. The key keeps the spelling its game
    // needs: binds of a relation with DCS actions get DCS's spelling, the others keep theirs.
    internal static class KeyboardModifierMerge
    {
        internal sealed class MergeResult
        {
            public string Name = string.Empty;
            public string Device = string.Empty;
            public string Key = string.Empty;
            public List<string> Merged = new List<string>();
            public int BindsChanged;

            public string Describe()
            {
                return string.Join(" + ", Merged) + " -> " + Name + " (" + Device + " " + Key + ")";
            }
        }

        public static List<MergeResult> MergeDuplicates()
        {
            List<MergeResult> results = new List<MergeResult>();
            Dictionary<string, Bind> binds = InternalDataManagement.AllBinds;
            if (binds == null || binds.Count == 0)
                return results;

            // device|key -> name -> number of binds that use it.
            Dictionary<string, Dictionary<string, int>> byInput = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> deviceOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Bind bind in binds.Values)
            {
                if (bind == null || bind.AllReformers == null)
                    continue;
                foreach (string reformer in bind.AllReformers)
                {
                    Modifier modifier = Modifier.ReformerToMod(reformer);
                    if (modifier == null || string.IsNullOrWhiteSpace(modifier.name) || string.IsNullOrWhiteSpace(modifier.key))
                        continue;
                    string input = InputKey(modifier);
                    Dictionary<string, int> names;
                    if (!byInput.TryGetValue(input, out names))
                    {
                        names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        byInput[input] = names;
                        deviceOf[input] = modifier.device.Trim();
                    }
                    int count;
                    names.TryGetValue(modifier.name.Trim(), out count);
                    names[modifier.name.Trim()] = count + 1;
                }
            }

            foreach (KeyValuePair<string, Dictionary<string, int>> input in byInput.OrderBy(i => i.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (input.Value.Count < 2)
                    continue;
                string survivor = input.Value
                    .OrderBy(n => KeyboardKeyNames.ModifierNameRank(n.Key))
                    .ThenByDescending(n => n.Value)
                    .ThenBy(n => n.Key, StringComparer.Ordinal)
                    .First().Key;
                MergeResult result = new MergeResult
                {
                    Name = survivor,
                    Device = deviceOf[input.Key],
                    Key = input.Key.Substring(input.Key.IndexOf('|') + 1),
                    Merged = input.Value.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList()
                };
                HashSet<string> mergedNames = new HashSet<string>(input.Value.Keys, StringComparer.OrdinalIgnoreCase);
                foreach (Bind bind in binds.Values)
                {
                    if (bind == null || bind.AllReformers == null || bind.AllReformers.Count == 0)
                        continue;
                    bool dcs = RelationHasDcs(bind.Rl);
                    bool changed = false;
                    List<string> rewritten = new List<string>();
                    foreach (string reformer in bind.AllReformers)
                    {
                        Modifier modifier = Modifier.ReformerToMod(reformer);
                        if (modifier == null || !mergedNames.Contains((modifier.name ?? string.Empty).Trim()) ||
                            !string.Equals(InputKey(modifier), input.Key, StringComparison.OrdinalIgnoreCase))
                        {
                            rewritten.Add(reformer);
                            continue;
                        }
                        Modifier merged = modifier.Copy();
                        merged.name = survivor;
                        if (dcs && KeyboardKeyNames.IsKeyboard(merged.device))
                            merged.key = KeyboardKeyNames.ToDcs(merged.key);
                        string text = merged.toReformerString();
                        if (!string.Equals(text, reformer, StringComparison.Ordinal))
                            changed = true;
                        rewritten.Add(text);
                    }
                    List<string> distinct = DistinctByModifier(rewritten);
                    if (!changed && distinct.Count == bind.AllReformers.Count)
                        continue;
                    bind.AllReformers = distinct;
                    result.BindsChanged++;
                }
                results.Add(result);
            }

            if (results.Count > 0)
                InternalDataManagement.ResyncBindsToMods();
            return results;
        }

        // A bind's modifiers without two of one name (the merge can make "LAlt" twice).
        private static List<string> DistinctByModifier(List<string> reformers)
        {
            List<string> output = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string reformer in reformers)
            {
                Modifier modifier = Modifier.ReformerToMod(reformer);
                string key = modifier == null ? reformer : (modifier.name ?? string.Empty).Trim() + "|" + InputKey(modifier);
                if (seen.Add(key))
                    output.Add(reformer);
            }
            return output;
        }

        private static string InputKey(Modifier modifier)
        {
            string device = (modifier.device ?? string.Empty).Trim();
            string key = KeyboardKeyNames.IsKeyboard(device) ? KeyboardKeyNames.ToDcs(modifier.key) : (modifier.key ?? string.Empty).Trim();
            return device.ToLowerInvariant() + "|" + key;
        }

        private static bool RelationHasDcs(Relation relation)
        {
            if (relation == null || relation.NODES == null || relation.NODES.Count == 0)
                return true;
            return relation.NODES.Any(n => n != null && (string.IsNullOrWhiteSpace(n.Game) || string.Equals(n.Game, "DCS", StringComparison.OrdinalIgnoreCase)));
        }
    }
}
