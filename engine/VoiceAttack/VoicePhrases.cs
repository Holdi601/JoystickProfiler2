using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace JoyPro.Engine
{
    // What the user says for a command. VoiceAttack's own signs: ";" between several phrases, "[a;b]" for a choice,
    // "[a;]" for a word that may be left out (its manual, "Dynamic command sections").
    internal static class VoicePhrases
    {
        internal const int MaxLength = 500;
        private const int MaxVariants = 4000;

        private static readonly Dictionary<string, string> Spoken = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "inc", "increase" }, { "dec", "decrease" }, { "incr", "increase" }, { "decr", "decrease" }, { "fwd", "forward" }, { "bwd", "backward" }, { "btn", "button" }, { "pb", "button" },
            { "sw", "switch" }, { "sel", "select" }, { "pwr", "power" }, { "eng", "engine" }, { "ldg", "landing" }, { "lt", "light" }, { "lts", "lights" }, { "wpn", "weapon" }, { "msl", "missile" },
            { "tgt", "target" }, { "jett", "jettison" }, { "emerg", "emergency" }, { "brk", "brake" }, { "thr", "throttle" }, { "rwy", "runway" }, { "prev", "previous" }, { "chan", "channel" }, { "freq", "frequency" }
        };

        // A phrase from a relation's or an action's name: "Landing Gear - UP/DOWN (Lever)" -> "landing gear up down".
        public static string FromName(string game, string name)
        {
            string text = ActionTexts.ExpandAbbreviations(game, name ?? string.Empty);
            string bare = Regex.Replace(text, @"\([^()]*\)|\[[^\[\]]*\]|<[^<>]*>", " ");
            if (bare.Any(char.IsLetter))
                text = bare;
            text = Regex.Replace(text, @"(?<=\p{Ll})(?=\p{Lu})", " ").Replace("&", " and ").Replace("%", " percent ");
            StringBuilder words = new StringBuilder();
            foreach (char c in text)
                words.Append(char.IsLetterOrDigit(c) || c == '\'' ? c : ' ');
            List<string> parts = new List<string>();
            foreach (string word in words.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string spoken;
                if (Spoken.TryGetValue(word, out spoken))
                    parts.Add(spoken);
                else
                    // (short names in capitals are said letter by letter: TMS, HUD, MFD)
                    parts.Add(word.Length <= 4 && word.All(char.IsUpper) && !Word(word) ? word : word.ToLowerInvariant());
                if (parts.Count > 1 && string.Equals(parts[parts.Count - 1], parts[parts.Count - 2], StringComparison.OrdinalIgnoreCase))
                    parts.RemoveAt(parts.Count - 1);
                if (parts.Count == 8)
                    break;
            }
            string phrase = string.Join(" ", parts);
            return phrase.Length > 80 ? phrase.Substring(0, 80).Trim() : phrase;
        }

        private static bool Word(string word)
        {
            return new[] { "UP", "DOWN", "ON", "OFF", "LEFT", "IN", "OUT", "AFT", "FWD", "OPEN", "GEAR", "FLAP", "STOP", "ALL", "TO", "NEXT", "MODE", "MENU", "ZOOM", "VIEW", "FIRE", "GUN", "HIGH", "LOW", "MAP", "AND", "OR", "THE" }.Contains(word);
        }

        // Unique in taken: "gear", "gear two", ...
        public static string Unique(string phrase, ICollection<string> taken)
        {
            string wanted = phrase.Length == 0 ? "command" : phrase;
            string[] numbers = { "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };
            string candidate = wanted;
            for (int n = 0; Variants(candidate).Any(taken.Contains); n++)
                candidate = wanted + " " + (n < numbers.Length ? numbers[n] : (n + 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
            return candidate;
        }

        public static string Clean(string phrase)
        {
            string text = Regex.Replace(phrase ?? string.Empty, @"[\p{Cc}\p{Cf}\s]+", " ").Trim();
            // No empty phrases between ";".
            return string.Join("; ", Split(text).Select(p => p.Trim()).Where(p => p.Length > 0));
        }

        // "" when the phrase can be used, else what is wrong with it.
        public static string Problem(string phrase)
        {
            if (phrase.Length == 0)
                return "Type what you want to say.";
            if (phrase.Length > MaxLength)
                return "The phrase is too long.";
            int open = 0;
            foreach (char c in phrase)
            {
                open += c == '[' ? 1 : c == ']' ? -1 : 0;
                if (open < 0 || open > 1)
                    return "The square brackets do not match: a choice is written as [one;two].";
            }
            if (open != 0)
                return "The square brackets do not match: a choice is written as [one;two].";
            if (!phrase.Any(char.IsLetterOrDigit))
                return "The phrase has no word in it.";
            return string.Empty;
        }

        // The phrases between ";" outside brackets.
        public static List<string> Split(string phrase)
        {
            List<string> parts = new List<string>();
            int from = 0, open = 0;
            for (int i = 0; i < phrase.Length; i++)
            {
                if (phrase[i] == '[')
                    open++;
                else if (phrase[i] == ']')
                    open--;
                else if (phrase[i] == ';' && open <= 0)
                {
                    parts.Add(phrase.Substring(from, i - from));
                    from = i + 1;
                }
            }
            parts.Add(phrase.Substring(from));
            return parts;
        }

        // Everything that can be said for the command, lower case, one space between words. A number range stays as it is.
        public static List<string> Variants(string phrase)
        {
            List<string> all = new List<string>();
            foreach (string part in Split(phrase ?? string.Empty))
            {
                List<string> said = new List<string> { string.Empty };
                foreach (Match piece in Regex.Matches(part, @"\[[^\[\]]*\]|[^\[\]]+"))
                {
                    string[] choices = piece.Value[0] == '[' ? piece.Value.Trim('[', ']').Split(';') : new[] { piece.Value };
                    if ((long)said.Count * choices.Length > MaxVariants)
                        choices = new[] { piece.Value };
                    said = said.SelectMany(s => choices.Select(c => s + " " + c)).ToList();
                }
                all.AddRange(said.Select(s => Regex.Replace(s, @"\s+", " ").Trim().ToLowerInvariant()).Where(s => s.Length > 0));
            }
            return all.Distinct(StringComparer.Ordinal).ToList();
        }
    }
}
