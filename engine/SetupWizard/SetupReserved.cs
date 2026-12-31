using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.Setup
{
    // Inputs reserved for other programs (docs/reserved-inputs.md) in a plan: the parts the planner, Auto Assign and the
    // app share. The list itself is the engine's (EngineReservedInputs).
    public static class SetupReserved
    {
        // "Left free for other programs: VKB Gladiator Button 17 (OpenKneeboard), ..." - "" without any.
        public static string LeftFree(IEnumerable<string> inputs)
        {
            List<string> parts = inputs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return parts.Count == 0 ? string.Empty : "Left free for other programs: " + string.Join(", ", parts) + ".";
        }

        // The name of a new modifier: name itself, unless the profile's modifier of that name sits on a reserved input
        // (onReserved) - then the next number no modifier has ("JoyPro Shift 2"). there: the profile's modifier of that name is
        // on the very button the new one goes to (an earlier run made it): the same modifier again, no "JoyPro Shift 3".
        public static string FreeModifierName(string name, Func<string, bool> onReserved, Func<string, bool> used, Func<string, bool> there)
        {
            if (!onReserved(name))
                return name;
            Match number = Regex.Match(name, @"^(.*\D)(\d+)$");
            string stem = number.Success ? number.Groups[1].Value : name + " ";
            int next = number.Success ? int.Parse(number.Groups[2].Value, CultureInfo.InvariantCulture) + 1 : 2;
            while (used(stem + next.ToString(CultureInfo.InvariantCulture)) && !there(stem + next.ToString(CultureInfo.InvariantCulture)))
                next++;
            return stem + next.ToString(CultureInfo.InvariantCulture);
        }
    }
}
