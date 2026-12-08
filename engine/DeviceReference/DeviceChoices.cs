#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace JoyPro.DeviceReference
{
    // A model the user may pick, with how likely it is (0..100) and why.
    public sealed class RankedCandidate
    {
        public RefDevice Model;
        public int Score;
        public string Why = string.Empty;

        public override string ToString()
        {
            return (Model == null ? "?" : Model.Id) + " " + Score.ToString(CultureInfo.InvariantCulture);
        }
    }

    // What JoyPro has to ask the user about a connected device before it can show the right picture (docs/
    // device-reference.md, "Which one is it?"):
    //   grip    - a base that takes exchangeable grips and does not say which one is on it;
    //   model   - one USB id for several products and nothing else tells them apart;
    //   unknown - not in the catalog: find it in the catalog, else pick the kind of device.
    public sealed class DeviceQuestion
    {
        public string Kind = string.Empty;
        public RefDevice Base;
        public List<RankedCandidate> Candidates = new List<RankedCandidate>();
        // For "unknown": the device class guessed from the inputs (DeviceClasses).
        public string GuessedClass = string.Empty;
        // (2.7.7) The question in other words: "Which MOZA device is this?" (one of several devices of the AB9's name),
        // "Which real device does this stand for?" (a virtual device). Hint: what to do.
        public string Ask = string.Empty;
        public string Hint = string.Empty;
        // A virtual device's question (SimHub bridge, vJoy): the answer is the real device it stands for.
        public bool ForVirtual;

        public string Title
        {
            get
            {
                if (Ask.Length > 0)
                    return Ask;
                switch (Kind)
                {
                    case "grip": return "Which grip is on your " + (Base == null ? "base" : ShortName(Base)) + "?";
                    case "model": return "Which one is it?";
                    default: return "Which device is this?";
                }
            }
        }

        private static string ShortName(RefDevice device)
        {
            string name = device.Name;
            int paren = name.IndexOf(" (", StringComparison.Ordinal);
            return paren > 0 ? name.Substring(0, paren) : name;
        }
    }

    public static class DeviceChoices
    {
        // The grips (or models) ranked by how well they fit what the device reports. Tolerant on purpose: driver
        // software (VPC Configurator, VKBDevCfg, the Rhino configurator) adds buttons through shift layers and remaps
        // them, so more buttons than the grip has - most of all a multiple of it - still fits; hats reported as
        // buttons still fit; a missing axis counts against a grip but does not exclude it.
        // (2.7.8) basis: the base whose grip is asked. Another maker's grip that fits it through an adapter (fitsBases)
        // reports through the base's USB id, so its own USB id does not count against it (a Virpil grip on a Virpil base
        // still does: Virpil sets the id per grip); and a grip made by the maker of the user's other
        // devices (probe.Related) is the more likely one (issue #9: WinWing panels and throttle, a WinWing grip on a MOZA AB9).
        public static List<RankedCandidate> Rank(IEnumerable<RefDevice> models, DeviceProbe probe, DeviceCatalog catalog, RefDevice identified, RefDevice basis = null)
        {
            string hand = probe == null ? string.Empty : DeviceIdentifier.HandFromName(probe.ProductName + " " + probe.InstanceName);
            List<RankedCandidate> ranked = new List<RankedCandidate>();
            // (2.7.8) A base that reports the same inputs whatever grip is on it (the AB9: 8 axes, 128 buttons, 1 hat): its
            // inputs tell nothing about the grip, so they count the same for every grip; the base maker's own grips first.
            bool sameShape = basis != null && basis.Reports != null && probe != null && probe.Buttons == basis.Reports[1] && (probe.Hats < 0 || probe.Hats == basis.Reports[2]);
            foreach (RefDevice model in (models ?? Enumerable.Empty<RefDevice>()).Where(m => m != null).GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                List<string> why = new List<string>();
                int score = sameShape ? 42 : SignatureScore(model, probe, catalog, why);
                if (sameShape && string.Equals(model.Base, basis.Id, StringComparison.OrdinalIgnoreCase))
                    score += 4;
                // (most sticks on such a base are flown right-handed; a left-hand grip only when the name says so)
                if (sameShape && model.Hand == "left" && hand.Length == 0)
                    score -= 2;
                if (hand.Length > 0)
                {
                    if (model.Hand == hand)
                    {
                        score += 10;
                        why.Add(hand + " hand");
                    }
                    else if (model.Hand == "left" || model.Hand == "right")
                    {
                        // The device's name gives the hand ("L-VPC ..."): a grip for the other hand hardly ever fits.
                        score -= 40;
                        why.Add("made for the " + model.Hand + " hand");
                    }
                    else
                    {
                        score += 5;
                    }
                }
                else
                {
                    score += 5;
                }
                if (identified != null && string.Equals(identified.Id, model.Id, StringComparison.OrdinalIgnoreCase))
                {
                    score += 6;
                    why.Add("USB id and name");
                }
                // The USB id the grip is known to report (Virpil sets it per grip type) counts; another one counts against it.
                string vidPid = probe == null ? string.Empty : DeviceCatalog.NormalizeVidPid(probe.VidPid);
                bool viaBase = basis != null && vidPid.Length > 0 && basis.VidPids.Contains(vidPid) && !model.VidPids.Contains(vidPid) &&
                               !string.Equals(model.Base, basis.Id, StringComparison.OrdinalIgnoreCase) && MakerKey(model.Vendor) != MakerKey(basis.Vendor);
                bool otherUsbId = false;
                if (vidPid.Length > 0 && model.VidPids.Count > 0 && !viaBase)
                {
                    if (model.VidPids.Contains(vidPid))
                    {
                        score += 12;
                        why.Add("USB id " + vidPid);
                    }
                    else
                    {
                        score -= 15;
                        otherUsbId = true;
                        why.Add("reports another USB id");
                    }
                }
                // The maker of the user's other devices: a moderate boost, never for a grip of the other hand or of another
                // USB id (those signals win).
                if (basis != null && !otherUsbId && (hand.Length == 0 || model.Hand == hand))
                {
                    RefDevice sameMaker = SameMaker(model, basis, probe);
                    if (sameMaker != null)
                    {
                        score += 8;
                        why.Add("same maker as your " + ShortName(sameMaker));
                    }
                }
                // A model with a reference photo is a product on sale (and easier to recognize).
                if (DevicePhotoDb.UsablePhotos(model).Count > 0)
                    score += 3;
                // Home-made grips are the rarest answer.
                if (model.Id.IndexOf("custom", StringComparison.OrdinalIgnoreCase) >= 0 || model.Id.IndexOf("diy", StringComparison.OrdinalIgnoreCase) >= 0)
                    score -= 10;
                if (string.Equals(model.Confidence, "high", StringComparison.OrdinalIgnoreCase))
                    score += 2;
                ranked.Add(new RankedCandidate { Model = model, Score = Math.Max(1, Math.Min(100, score)), Why = string.Join(", ", why) });
            }
            return ranked.OrderByDescending(r => r.Score).ThenBy(r => r.Model.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // The first of the user's other devices (probe.Related: connected or in the profile) made by the grip's maker; not
        // the base itself or its add-ons (JoyPro adds those to the list, they say nothing about the user's choice).
        private static RefDevice SameMaker(RefDevice model, RefDevice basis, DeviceProbe probe)
        {
            string maker = MakerKey(model.Vendor);
            if (maker.Length == 0 || probe == null || probe.Related == null)
                return null;
            return probe.Related.FirstOrDefault(r => r != null && !r.Virtual && MakerKey(r.Vendor) == maker &&
                                                     !string.Equals(r.Id, basis.Id, StringComparison.OrdinalIgnoreCase) &&
                                                     !basis.AddOns.Any(a => string.Equals(a, r.Id, StringComparison.OrdinalIgnoreCase)));
        }

        // "WinWing (WinCtrl)" -> "winwing", "Virpil Controls (VPC)" -> "virpilcontrols"; generic vendor groups count as none.
        private static string MakerKey(string vendor)
        {
            string v = vendor ?? string.Empty;
            int paren = v.IndexOf('(');
            if (paren >= 0)
                v = v.Substring(0, paren);
            if (v.IndexOf('/') >= 0 || v.IndexOf("generic", StringComparison.OrdinalIgnoreCase) >= 0 || v.IndexOf("misc", StringComparison.OrdinalIgnoreCase) >= 0 ||
                v.IndexOf("others", StringComparison.OrdinalIgnoreCase) >= 0)
                return string.Empty;
            return new string(v.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        private static string ShortName(RefDevice device)
        {
            string name = device.Name ?? string.Empty;
            int paren = name.IndexOf(" (", StringComparison.Ordinal);
            return paren > 0 ? name.Substring(0, paren) : name;
        }

        // 0..85 from buttons, hats and axes (the hand and the identification add the rest).
        private static int SignatureScore(RefDevice model, DeviceProbe probe, DeviceCatalog catalog, List<string> why)
        {
            RefDevice baseModel = catalog == null ? null : catalog.BaseOf(model);
            IEnumerable<RefControl> controls = model.AllControls.Concat(baseModel == null ? Enumerable.Empty<RefControl>() : baseModel.AllControls);
            DeviceSignature sig = DeviceSignature.Of(controls.Select(c => c.Input));
            bool known = sig.MaxButton > 0 || sig.Hats > 0 || (sig.Axes != null && sig.Axes.Count > 0);
            if (!known || probe == null)
            {
                why.Add("inputs not on record");
                return 40;
            }
            int score = 0;
            // Buttons 0..40.
            int b = sig.MaxButton, bd = probe.Buttons;
            if (bd < 0 || b == 0)
                score += 20;
            else if (bd == b)
            {
                score += 40;
                why.Add(b.ToString(CultureInfo.InvariantCulture) + " buttons");
            }
            else if (bd > b && bd % b == 0)
            {
                score += 34;
                why.Add(bd.ToString(CultureInfo.InvariantCulture) + " buttons = " + (bd / b).ToString(CultureInfo.InvariantCulture) + " layers of " + b.ToString(CultureInfo.InvariantCulture));
            }
            else if (bd > b)
            {
                score += 15 + (int)Math.Round(17.0 * b / bd);
                why.Add(b.ToString(CultureInfo.InvariantCulture) + " of " + bd.ToString(CultureInfo.InvariantCulture) + " buttons");
            }
            else
            {
                score += (int)Math.Round(10.0 * bd / b);
                why.Add("has " + b.ToString(CultureInfo.InvariantCulture) + " buttons, the device reports " + bd.ToString(CultureInfo.InvariantCulture));
            }
            // Hats 0..20 (some drivers report hats as buttons).
            int h = sig.Hats, hd = probe.Hats;
            if (hd < 0)
                score += 10;
            else if (h == hd)
                score += 20;
            else if (hd > h)
                score += 14;
            else
                score += 8;
            // Axes 0..25.
            if (sig.Axes == null || sig.Axes.Count == 0 || probe.Axes == null)
                score += 12;
            else
            {
                HashSet<string> axes = new HashSet<string>(probe.Axes.Select(a => NormalizeAxis(a)), StringComparer.OrdinalIgnoreCase);
                int present = sig.Axes.Count(a => axes.Contains(NormalizeAxis(a)));
                score += (int)Math.Round(25.0 * present / sig.Axes.Count);
                if (present < sig.Axes.Count)
                    why.Add((sig.Axes.Count - present).ToString(CultureInfo.InvariantCulture) + " axis/axes missing");
            }
            return score;
        }

        private static string NormalizeAxis(string axis)
        {
            string a = (axis ?? string.Empty).Trim().ToUpperInvariant();
            return a.StartsWith("JOY_", StringComparison.Ordinal) ? a : "JOY_" + a;
        }

        // (2.7.8) The identification may end in "Which grip is on your base?": the host then passes the user's other devices
        // (probe.Related), whose maker ranks the grips.
        public static bool MayAskGrip(DeviceMatch match)
        {
            return match != null && (match.Choices.Any(c => c != null && c.IsGrip) || (match.Model != null && match.Model.IsGrip));
        }

        // What the user has to confirm about a connected device; null when its model is certain. A grip counts as
        // certain only when the device's name says which grip it is (VKB names the grip, a Virpil base or a Rhino
        // does not), or when the user picked it before (the host passes the remembered choice instead of asking).
        public static DeviceQuestion Question(DeviceMatch match, DeviceProbe probe, DeviceCatalog catalog)
        {
            if (match == null || catalog == null)
                return null;
            // (2.7.7) A virtual device (SimHub Controller Remapper Bridge, vJoy): which real device it stands for.
            if (match.Model != null && match.Model.Virtual)
                return VirtualQuestion(probe, catalog);
            // (2.7.7) An add-on on a base's port reporting under the base's name: suggested by its inputs, else asked.
            if (match.Method == "addon")
            {
                if (match.Model != null)
                    return null;
                RefDevice reporting = match.Choices.LastOrDefault(c => c.AddOns.Count > 0);
                return MakerQuestion(reporting, match.Choices, probe, catalog);
            }
            // (2.7.7) Several connected devices of a base's name whose add-ons report under it (two "MOZA AB9 FFB Base":
            // the AB9 and the MTP on its RJ11 port): which one is this - never all of them the stick base.
            RefDevice nameBase = match.Model != null && match.Model.Kind == "base" ? match.Model : match.BaseModel ?? (match.Model != null ? catalog.BaseOf(match.Model) : null);
            if (probe != null && probe.Twins > 0 && nameBase != null && nameBase.AddOns.Count > 0)
                return MakerQuestion(nameBase, new[] { nameBase }.Concat(nameBase.AddOns.Select(catalog.Find).Where(a => a != null)).ToList(), probe, catalog);
            if (match.Model == null && match.Choices.Count > 0)
            {
                RefDevice baseModel = match.BaseModel ?? catalog.BaseOf(match.Choices[0]);
                return new DeviceQuestion { Kind = baseModel != null ? "grip" : "model", Base = baseModel, Candidates = Rank(match.Choices, probe, catalog, null, baseModel) };
            }
            if (match.Model == null)
            {
                return new DeviceQuestion { Kind = "unknown", GuessedClass = DeviceClasses.Guess(probe) };
            }
            // Found only by a part of its name ("... Rudder" is not the Thrustmaster TFRP): a guess, not the model. The
            // device counts as unknown; the guess is offered first.
            if (match.Method == "partial")
            {
                return new DeviceQuestion { Kind = "unknown", GuessedClass = DeviceClasses.Guess(probe), Candidates = Rank(new[] { match.Model }, probe, catalog, null) };
            }
            RefDevice model = match.Model;
            // (2.7.7) The stock product of a base that takes other grips (the Warthog stick: its base also takes the
            // F-16C and F/A-18C grips, same USB id and name): shown first, and the user is asked which grip it is.
            if (!model.IsGrip && match.Choices.Count > 1 && match.Choices.Any(c => c.IsGrip))
            {
                RefDevice stockBase = match.BaseModel ?? catalog.BaseOf(match.Choices.First(c => c.IsGrip));
                return new DeviceQuestion { Kind = "grip", Base = stockBase, Candidates = Rank(match.Choices, probe, catalog, model, stockBase) };
            }
            RefDevice basis = match.BaseModel ?? catalog.BaseOf(model);
            if (model.IsGrip && basis != null)
            {
                List<RefDevice> grips = catalog.GripsOf(basis.Id);
                if (!grips.Any(g => string.Equals(g.Id, model.Id, StringComparison.OrdinalIgnoreCase)))
                    grips.Add(model);
                if (grips.Count >= 2 && !NameSaysGrip(model, basis, probe, grips))
                    return new DeviceQuestion { Kind = "grip", Base = basis, Candidates = Rank(grips, probe, catalog, model, basis) };
                return null;
            }
            // One USB id, several products, and the name did not decide (V2 / V3 of pedals ...; the Warthog Throttle and
            // Dual Throttle report the same id and the same name "Throttle - HOTAS Warthog").
            // (2.7.7) Also several models of one name and no USB id (VKB BlackBox Mk2/Mk3, the PFC yokes), and an add-on
            // that reports like its main unit (the TCA Quadrant Add-On).
            Func<RefDevice, bool> answer = d => d.Kind != "base" && (!d.IsGrip || !string.Equals(catalog.Find(d.Base)?.Kind, "base", StringComparison.OrdinalIgnoreCase));
            if (match.Method == "name" && probe != null)
            {
                string named = DeviceCatalog.Normalize(probe.Name);
                List<RefDevice> alike = catalog.Devices.Where(d => answer(d) && named.Length > 0 && d.Names.Any(n => DeviceCatalog.Normalize(n) == named)).ToList();
                if (alike.Count >= 2 && !(NameNamesAll(probe, alike) && SameInputs(alike)))
                    return new DeviceQuestion { Kind = "model", Candidates = Rank(alike, probe, catalog, model) };
            }
            if ((match.Method == "vidpid" || match.Method == "exact") && probe != null)
            {
                string vidPid = DeviceCatalog.NormalizeVidPid(probe.VidPid);
                List<RefDevice> same = catalog.Devices.Where(d => answer(d) && vidPid.Length > 0 && d.VidPids.Contains(vidPid)).ToList();
                if (match.Method == "exact")
                {
                    string named = DeviceCatalog.Normalize(probe.Name);
                    same = same.Where(d => d.Names.Any(n => DeviceCatalog.Normalize(n) == named)).ToList();
                }
                if (same.Count >= 2 && !(NameNamesAll(probe, same) && SameInputs(same)))
                    return new DeviceQuestion { Kind = "model", Candidates = Rank(same, probe, catalog, model) };
            }
            return null;
        }

        // "Which MOZA device is this?": the base and the add-ons on its port, the binds (a lever bound to thrust: the MTP)
        // first, else the inputs.
        private static DeviceQuestion MakerQuestion(RefDevice basis, List<RefDevice> models, DeviceProbe probe, DeviceCatalog catalog)
        {
            string maker = basis != null && basis.Vendor.Length > 0 ? basis.Vendor : "this maker's";
            List<RankedCandidate> ranked = Rank(models, probe, catalog, null);
            ranked = DeviceBindHints.Rank(ranked, probe == null ? null : probe.Binds, catalog);
            // The combined entry (several devices in one) after the single ones: it is the answer only when the user says so.
            ranked = ranked.Where(r => r.Model.Combines.Count == 0).Concat(ranked.Where(r => r.Model.Combines.Count > 0)).ToList();
            return new DeviceQuestion
            {
                Kind = "model",
                Ask = "Which " + maker + " device is this?",
                Hint = "Devices on the port of the " + (basis != null ? basis.Name : "base") + " report under its name. Pick which one this is; JoyPro remembers it for this device.",
                Candidates = ranked
            };
        }

        // "Which real device does this stand for?": the user's other devices (connected or in the profile), those the
        // binds in the games point to first; none known: find it in the catalog.
        public static DeviceQuestion VirtualQuestion(DeviceProbe probe, DeviceCatalog catalog)
        {
            List<RefDevice> related = (probe == null || probe.Related == null ? new List<RefDevice>() : probe.Related)
                .Where(r => r != null && !r.Virtual).GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            List<RankedCandidate> ranked = related.Select(r => new RankedCandidate { Model = r, Score = 0, Why = string.Empty }).ToList();
            ranked = DeviceBindHints.Rank(ranked, probe == null ? null : probe.Binds, catalog);
            return new DeviceQuestion
            {
                Kind = ranked.Count > 0 ? "model" : "unknown",
                GuessedClass = "virtual",
                ForVirtual = true,
                Ask = "Which real device does this stand for?",
                Hint = "A virtual device (SimHub, vJoy, Joystick Gremlin) passes on a real device's inputs. Pick that device; this one then uses its layout and picture.",
                Candidates = ranked
            };
        }

        // The device's own name lists every one of these models, and they have the same inputs: "MFG Crosswind V2/3" for
        // the Crosswind V2 and V3. The answer would change nothing about its binds, so JoyPro does not ask (Model... on the
        // Layout page can still say which one it is).
        private static bool NameNamesAll(DeviceProbe probe, List<RefDevice> models)
        {
            string raw = (probe.ProductName ?? string.Empty).Length > 0 ? probe.ProductName : DeviceProbe.RemoveGuid(probe.InstanceName ?? string.Empty);
            if (raw == null || raw.IndexOfAny(new[] { '/', '&', ',', '_' }) < 0 || models.Count == 0)
                return false;
            string name = DeviceCatalog.Normalize(raw);
            List<string> names = models.SelectMany(m => m.Names).Select(DeviceCatalog.Normalize).Where(n => n.Length > 0).Distinct().ToList();
            if (names.Count < models.Count)
                return false;
            // What the models' names have in common comes first in the device's name, then what tells them apart.
            string common = names[0];
            foreach (string other in names.Skip(1))
            {
                int n = 0;
                while (n < common.Length && n < other.Length && common[n] == other[n])
                    n++;
                common = common.Substring(0, n);
            }
            if (common.Length < 4 || !name.StartsWith(common, StringComparison.Ordinal))
                return false;
            string rest = name.Substring(common.Length);
            return names.All(n => n.Length > common.Length && rest.Contains(n.Substring(common.Length)));
        }

        private static bool SameInputs(List<RefDevice> models)
        {
            Func<RefDevice, string> inputs = m => string.Join(",", m.AllControls.Select(c => c.Input).Where(i => !string.IsNullOrEmpty(i)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(i => i, StringComparer.OrdinalIgnoreCase));
            return models.Select(inputs).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;
        }

        // Whether the device's own name tells this grip apart from the other grips of the base: a word of the grip's
        // name that is not in the base's name ("Modern Combat" for the VKB MCG); the exact product name only counts
        // when no other grip and not the base carry it.
        public static bool NameSaysGrip(RefDevice grip, RefDevice basis, DeviceProbe probe, List<RefDevice> grips)
        {
            if (probe == null)
                return false;
            string name = DeviceCatalog.Normalize(probe.ProductName + " " + DeviceProbe.RemoveGuid(probe.InstanceName));
            string product = DeviceCatalog.Normalize(probe.Name);
            bool exactOnlyHere = grip.Names.Any(n => DeviceCatalog.Normalize(n) == product) &&
                                 !basis.Names.Any(n => DeviceCatalog.Normalize(n) == product) &&
                                 !grips.Where(g => !string.Equals(g.Id, grip.Id, StringComparison.OrdinalIgnoreCase)).Any(g => g.Names.Any(n => DeviceCatalog.Normalize(n) == product));
            if (exactOnlyHere)
                return true;
            HashSet<string> baseWords = Words(basis.Name);
            baseWords.UnionWith(Words(basis.Vendor));
            foreach (string word in Words(grip.Name))
            {
                if (word.Length < 3 || baseWords.Contains(word) || Generic.Contains(word))
                    continue;
                if (name.Contains(word))
                    return true;
            }
            return false;
        }

        private static readonly HashSet<string> Generic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "grip", "stick", "joystick", "flightstick", "with", "the", "and", "for", "layout", "configurator", "edition", "classic",
            "buttons", "button", "right", "left", "hand", "vpc", "virpil", "vkb", "vkbsim", "thrustmaster", "winwing", "winctrl", "on",
            "rhino", "base", "adapter", "rev", "version", "new", "old", "discontinued", "constellation"
        };

        private static HashSet<string> Words(string text)
        {
            HashSet<string> words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string current = string.Empty;
            foreach (char c in (text ?? string.Empty).ToLowerInvariant() + " ")
            {
                if (char.IsLetterOrDigit(c))
                {
                    current += c;
                    continue;
                }
                if (current.Length > 0)
                    words.Add(current);
                current = string.Empty;
            }
            return words;
        }
    }
}
