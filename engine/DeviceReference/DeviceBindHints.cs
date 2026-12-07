using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.DeviceReference
{
    // (2.7.7, tester with three SimHub Controller Remapper Bridges and two "MOZA AB9 FFB Base") Which real device a virtual
    // device mirrors - or which device of several of one name it is - from what its inputs do in the games: flaps, gear,
    // lights and push-to-talk are a throttle's; guns, sight and padlock a stick's; hover, altitude / heading holds, the
    // turbine's RPM and the spot light a helicopter collective's; rudder and toe brakes the pedals'. A candidate of that
    // kind is suggested first, the user confirms. Also a lever axis (Rx / Ry / Z bound to thrust) points to a throttle.
    public static class DeviceBindHints
    {
        private static readonly Dictionary<string, Regex> Words = new Dictionary<string, Regex>(StringComparer.Ordinal)
        {
            { "stick", new Regex(@"\bgun(s)?\b|cannon|trigger|weapon release|pickle|\bbomb|missile|rocket|\bfire\b|\bsight\b|padlock|\btms\b|\bdms\b|target management|display management|\btrim\b|nose ?wheel|\bnws\b|disconnect|\bpitch\b|\broll\b|aileron|elevator|cyclic|master mode|undesignate|zoom", RegexOptions.IgnoreCase | RegexOptions.Compiled) },
            { "throttle", new Regex(@"throttle|thrust|power lever|\bflaps?\b|\bgear\b|speed ?brake|air ?brake|nav(igation)? light|formation light|\bptt\b|push.to.talk|\bmic\b|\bradio\b|\bcomm\b|boat switch|china hat|\bcage\b|countermeasure|\bchaff\b|\bflare|\bcms\b|afterburner|\bidle\b|antenna|cursor|\bslew\b|mixture|propeller", RegexOptions.IgnoreCase | RegexOptions.Compiled) },
            { "collective", new Regex(@"collective|\bhover|altitude hold|height hold|heading hold|barometric hold|route hold|autopilot|\bturbine|\brpm\b|governor|spot ?light|search ?light|\bfree.turbine|engine power", RegexOptions.IgnoreCase | RegexOptions.Compiled) },
            { "pedals", new Regex(@"rudder|\byaw\b|toe brake|wheel brake|\bbrakes?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled) }
        };

        // The kind of controller a model is for these hints: stick, throttle, collective, pedals, or empty.
        public static string KindOf(RefDevice model, DeviceCatalog catalog)
        {
            if (model == null)
                return string.Empty;
            switch (model.Kind)
            {
                case "base":
                    // (a throttle or collective base - WinWing's GEMINI THROTTLE COLLECTIVE BASE - is no stick)
                    return model.Name.IndexOf("throttle", StringComparison.OrdinalIgnoreCase) >= 0 || model.Name.IndexOf("collective", StringComparison.OrdinalIgnoreCase) >= 0 ? string.Empty : "stick";
                case "stick":
                case "hotas":
                case "yoke":
                    return "stick";
                case "throttle":
                case "quadrant":
                    return "throttle";
                case "collective":
                    return "collective";
                case "pedals":
                    return "pedals";
            }
            return string.Empty;
        }

        // Hits per kind of the binds' action names (input -> action names).
        public static Dictionary<string, int> Hits(IDictionary<string, string> binds)
        {
            Dictionary<string, int> hits = Words.Keys.ToDictionary(k => k, k => 0, StringComparer.Ordinal);
            if (binds == null)
                return hits;
            foreach (KeyValuePair<string, string> bind in binds)
            {
                string action = bind.Value ?? string.Empty;
                foreach (KeyValuePair<string, Regex> word in Words)
                {
                    if (word.Value.IsMatch(action))
                        hits[word.Key]++;
                }
                // A lever axis bound to thrust / throttle: a throttle (Rx / Ry / Z levers).
                string input = (bind.Key ?? string.Empty).ToUpperInvariant();
                if (Regex.IsMatch(input, @"^JOY_(RX|RY|Z|SLIDER\d?)$") && Regex.IsMatch(action, @"thrust|throttle|power lever", RegexOptions.IgnoreCase))
                    hits["throttle"] += 2;
            }
            return hits;
        }

        // The kind the binds point to (most hits, at least two and more than any other kind), else empty.
        public static string KindOfBinds(IDictionary<string, string> binds)
        {
            Dictionary<string, int> hits = Hits(binds);
            List<KeyValuePair<string, int>> order = hits.OrderByDescending(h => h.Value).ToList();
            return order[0].Value >= 2 && order[0].Value > order[1].Value ? order[0].Key : string.Empty;
        }

        // The candidates ranked by the binds: the kind the binds point to first, then the inputs used fit (the highest
        // button bound within the model's buttons); the order of equal ones is kept. why: per model, a short reason.
        public static List<RankedCandidate> Rank(List<RankedCandidate> candidates, IDictionary<string, string> binds, DeviceCatalog catalog)
        {
            if (candidates == null || binds == null || binds.Count == 0)
                return candidates ?? new List<RankedCandidate>();
            string kind = KindOfBinds(binds);
            int highButton = binds.Keys.Select(ButtonNumber).DefaultIfEmpty(0).Max();
            List<string> sample = binds.Values.Where(v => kind.Length > 0 && Words[kind].IsMatch(v ?? string.Empty)).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
            List<KeyValuePair<RankedCandidate, int>> scored = new List<KeyValuePair<RankedCandidate, int>>();
            int index = 0;
            foreach (RankedCandidate candidate in candidates)
            {
                int score = 0;
                if (kind.Length > 0 && KindOf(candidate.Model, catalog) == kind)
                {
                    score += 100;
                    candidate.Why = "its binds in your games are " + kind + " functions (" + string.Join(", ", sample) + ")" + (candidate.Why.Length > 0 ? "; " + candidate.Why : string.Empty);
                }
                int maxButton = candidate.Model == null ? 0 : candidate.Model.Signature.MaxButton;
                if (highButton > 0 && maxButton >= highButton)
                    score += 5;
                scored.Add(new KeyValuePair<RankedCandidate, int>(candidate, score * 1000 - index++));
            }
            return scored.OrderByDescending(s => s.Value).Select(s => s.Key).ToList();
        }

        private static int ButtonNumber(string input)
        {
            Match m = Regex.Match(input ?? string.Empty, @"^JOY_BTN(\d+)$", RegexOptions.IgnoreCase);
            int n;
            return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
        }
    }
}
