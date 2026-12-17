using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.Engine
{
    // JoyPro 1 put a bind's modifiers in front of the name it wrote into the game's files and profiles
    // ("IGM§Seat Height Up"). JoyPro 2 shows the modifiers beside the bind: the name becomes "Seat Height Up (IGM)", in
    // an import (EngineDcsImport) and in every profile that is loaded (InternalDataManagement.ResyncRelations). The
    // modifier stays in the name: the same action without it often has a relation of its own. When the profile's
    // "Seat Height Up" has the same modifiers on another device, the device tells them apart: "Seat Height Up (FFB-Bridge)".
    internal static class EngineOldNames
    {
        private const char Separator = '§';

        // A copy's "__3" and a number " (2)" stay at the end.
        private static readonly Regex TailRegex = new Regex(@"(?<tail>(?: \(\d+\))?(?:__\d+)?)$", RegexOptions.Compiled);

        internal static bool IsOld(string name)
        {
            return name != null && name.IndexOf(Separator) >= 0 && Title(name) != name;
        }

        // The action's title alone: "IGM§Seat Height Up" -> "Seat Height Up".
        internal static string Title(string name)
        {
            if (name == null || name.IndexOf(Separator) < 0)
                return name;
            string title = name.Substring(name.LastIndexOf(Separator) + 1).Trim();
            return title.Length == 0 ? name : title;
        }

        // "IGM§Seat Height Up (2)" -> "Seat Height Up (IGM) (2)".
        internal static string RelationName(string name)
        {
            if (!IsOld(name))
                return name;
            List<string> modifiers = name.Substring(0, name.LastIndexOf(Separator)).Split(Separator).Select(p => p.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            string title = Title(name);
            if (modifiers.Count == 0)
                return title;
            string tail = TailRegex.Match(title).Groups["tail"].Value;
            string body = title.Substring(0, title.Length - tail.Length);
            return body.Length == 0 ? title : body + Suffix(modifiers) + tail;
        }

        // "Seat Height Up (IGM)" on a bind with the modifier IGM -> "Seat Height Up".
        internal static string WithoutModifiers(string name, Bind bind)
        {
            string title = Title(name) ?? string.Empty;
            if (bind == null || bind.AllReformers == null || !title.EndsWith(")", StringComparison.Ordinal))
                return title;
            List<string> modifiers = bind.AllReformers.Select(r => (r ?? string.Empty).Split(Separator)[0].Trim()).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string suffix in new[] { Suffix(modifiers), Suffix(Enumerable.Reverse(modifiers).ToList()), Suffix(new List<string> { DeviceName(bind) }) })
            {
                if (suffix.Length > 3 && title.Length > suffix.Length && title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    return title.Substring(0, title.Length - suffix.Length);
            }
            return title;
        }

        private static string DeviceName(Bind bind)
        {
            string device = (bind == null ? null : bind.Joystick) ?? string.Empty;
            int guid = device.IndexOf(" {", StringComparison.Ordinal);
            return (guid > 0 ? device.Substring(0, guid) : device).Trim();
        }

        private static string ModifierKeys(Bind bind)
        {
            return string.Join("|", (bind.AllReformers ?? new List<string>()).Select(r => (r ?? string.Empty).Split(Separator)[0].Trim().ToUpperInvariant()).Distinct().OrderBy(r => r, StringComparer.Ordinal));
        }

        // The profile already has the action's own relation with the same modifiers, on another device.
        private static bool DiffersByDevice(string name, Dictionary<string, Bind> binds)
        {
            Bind bind, twin;
            return binds.TryGetValue(name, out bind) && bind != null && binds.TryGetValue(TailRegex.Replace(Title(name), string.Empty), out twin) && twin != null &&
                   ModifierKeys(bind) == ModifierKeys(twin) && DeviceName(bind).Length > 0 && !string.Equals(DeviceName(bind), DeviceName(twin), StringComparison.OrdinalIgnoreCase);
        }

        private static string Suffix(List<string> modifiers)
        {
            return " (" + string.Join(" + ", modifiers) + ")";
        }

        // The relations and binds in memory; the number of relations renamed.
        internal static int CleanProfile()
        {
            Dictionary<string, Relation> relations = InternalDataManagement.AllRelations;
            Dictionary<string, Bind> binds = InternalDataManagement.AllBinds;
            foreach (Bind bind in binds.Values)
            {
                if (bind != null)
                    bind.AdditionalImportInfo = Title(bind.AdditionalImportInfo);
            }
            List<string> old = relations.Keys.Concat(binds.Keys).Where(IsOld).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList();
            foreach (string name in old)
            {
                string title = Title(name);
                string wanted = DiffersByDevice(name, binds) ? TailRegex.Replace(title, string.Empty) + Suffix(new List<string> { DeviceName(binds[name]) }) : RelationName(name);
                string final = wanted;
                for (int n = 2; relations.Keys.Concat(binds.Keys).Any(k => string.Equals(k, final, StringComparison.OrdinalIgnoreCase)); n++)
                    final = wanted + " (" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
                Relation relation;
                if (relations.TryGetValue(name, out relation))
                {
                    relations.Remove(name);
                    if (relation != null)
                        relation.NAME = final;
                    relations[final] = relation;
                }
                Bind bind;
                if (binds.TryGetValue(name, out bind))
                {
                    binds.Remove(name);
                    binds[final] = bind;
                }
                EngineDismissedSuggestions.Rename(name, final);
                Axis.BindTuning.RenameLinks(name, final);
            }
            return old.Count;
        }
    }
}
