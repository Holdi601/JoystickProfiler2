#if NET
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace JoyPro.DeviceReference
{
    // What Windows tells about a connected device: USB VID:PID, the HID product string, the DirectInput instance name
    // and (when known) its buttons, hats and axes. Buttons / Hats below 0 mean unknown.
    public sealed class DeviceProbe
    {
        public string VidPid = string.Empty;
        public string ProductName = string.Empty;
        public string InstanceName = string.Empty;
        public int Buttons = -1;
        public int Hats = -1;
        // DirectInput axis tokens (JOY_X ... JOY_SLIDER2); null = unknown.
        public List<string> Axes;
        // (2.7.7) Other connected devices of the same name (two "MOZA AB9 FFB Base": the AB9 and the MTP on its RJ11 port).
        public int Twins;
        // (2.7.7) For a virtual device (SimHub bridge, vJoy) or one of several of one name: the models of the user's other
        // devices (connected or in the profile) it may stand for, and what its inputs do in the games (input -> action
        // names), which tell which one it mirrors.
        public List<RefDevice> Related;
        public Dictionary<string, string> Binds;

        public string Name
        {
            get
            {
                string product = (ProductName ?? string.Empty).Trim();
                return product.Length > 0 ? product : RemoveGuid(InstanceName);
            }
        }

        public static string RemoveGuid(string value)
        {
            string text = (value ?? string.Empty).Trim();
            int open = text.LastIndexOf('{');
            return open > 0 && text.EndsWith("}", StringComparison.Ordinal) ? text.Substring(0, open).Trim() : text;
        }
    }

    public sealed class DeviceMatch
    {
        // The model (a grip when the base takes several and one was told apart); null = not in the catalog.
        public RefDevice Model;
        public RefDevice BaseModel;
        // Several grips fit the base and none could be told apart: the user picks one (best fit first). With Model set
        // (the stock grip of the base, shown) these are the alternatives.
        public List<RefDevice> Choices = new List<RefDevice>();
        // How it was found, in words ("USB id 231D:0125 and product name", "button count 29 of 3 grips").
        public string Reason = string.Empty;
        // exact (USB id and name), vidpid, name, signature (grip told apart by its inputs), partial (name contains),
        // choice (grip needed), none.
        public string Method = "none";

        public bool Found { get { return Model != null; } }
    }

    // Finds the catalog model of a device: USB VID:PID first, then the exact HID name; grips on a base that reports one
    // USB id for several grips are told apart by an exact product name, the hand ("L-VPC ..."), and the inputs the
    // device reports (highest button, axes, hats). Mirrors the engine's roster (EngineDeviceKb.BuildRoster).
    public static class DeviceIdentifier
    {
        public static DeviceMatch Identify(DeviceCatalog catalog, DeviceProbe probe)
        {
            DeviceMatch match = new DeviceMatch();
            if (catalog == null || probe == null)
                return match;
            List<RefDevice> kb = catalog.Devices;
            string vidPid = DeviceCatalog.NormalizeVidPid(probe.VidPid);
            string name = DeviceCatalog.Normalize(probe.Name);
            string instance = DeviceCatalog.Normalize(DeviceProbe.RemoveGuid(probe.InstanceName));

            Dictionary<string, string> claimed = ClaimedOf(catalog);
            Func<RefDevice, bool> makerFits = k => DeviceMatchRules.MakerFits(vidPid, k.Vendor, k.VidPids, claimed);
            List<RefDevice> byId = vidPid.Length > 0 ? kb.Where(k => k.VidPids.Contains(vidPid)).ToList() : new List<RefDevice>();
            List<RefDevice> byName = kb.Where(k => k.Names.Any(n => NameEquals(n, name, instance)) && makerFits(k)).ToList();
            List<RefDevice> candidates;
            string method;
            if (byId.Count > 0 && byName.Count > 0 && byId.Intersect(byName).Any())
            {
                candidates = byId.Intersect(byName).Concat(byId.Where(k => k.IsGrip || k.Kind == "base")).Distinct().ToList();
                method = "exact";
            }
            else if (byId.Count > 0)
            {
                candidates = byId;
                method = "vidpid";
            }
            else if (byName.Count > 0)
            {
                candidates = byName;
                method = "name";
            }
            else
            {
                // A distinctive catalog name inside the device's name, of the device's maker; never generic words.
                string rawName = probe.Name;
                candidates = kb.Where(k => k.Kind != "base" && makerFits(k) && k.Names.Concat(new[] { k.Name }).Any(n => DeviceMatchRules.PartialNameFits(rawName, n)))
                    .OrderByDescending(k => k.Names.Concat(new[] { k.Name }).Select(DeviceCatalog.Normalize).Max(n => name.Contains(n) ? n.Length : 0))
                    .Take(1).ToList();
                method = candidates.Count > 0 ? "partial" : "none";
            }
            if (candidates.Count == 0)
            {
                match.Reason = "not in the device catalog";
                return match;
            }

            List<RefDevice> bases = candidates.Where(c => c.Kind == "base").ToList();
            // (2.7.7) An add-on on a base's port that reports under the base's name (the MOZA MTP throttle / MTLP panel on
            // the AB9's RJ11 port show up as "MOZA AB9 FFB Base"): told by its inputs, which are not the base's.
            RefDevice reporting = bases.FirstOrDefault(b => b.AddOns.Count > 0 && b.Reports != null);
            if (reporting != null && ShapeKnown(probe) && !ShapeIs(reporting.Reports, probe))
            {
                List<RefDevice> addOns = reporting.AddOns.Select(catalog.Find).Where(a => a != null).ToList();
                List<RefDevice> fit = AddOnsByShape(addOns, probe);
                match.Choices = fit.Concat(addOns).Concat(new[] { reporting }).Distinct().ToList();
                match.Method = "addon";
                if (fit.Count == 1)
                {
                    match.Model = fit[0];
                    match.Reason = "reports under the name of the " + reporting.Name + " with other inputs than the base (" + Describe(probe) + "): the " + fit[0].Name + " on its port";
                }
                else
                {
                    match.Reason = "reports under the name of the " + reporting.Name + " with other inputs than the base (" + Describe(probe) + "): one of the devices on its port";
                }
                return match;
            }
            List<RefDevice> grips = candidates.Where(c => c.IsGrip).ToList();
            foreach (RefDevice b in bases)
                grips.AddRange(catalog.GripsOf(b.Id).Where(k => !grips.Contains(k)));

            List<RefDevice> allGrips = grips.ToList();
            // "A + B" names the parts' set (both F-15EX handles).
            HashSet<string> baseNames = new HashSet<string>(bases.SelectMany(x => x.Names.Concat(new[] { x.Name })).Select(DeviceCatalog.Normalize), StringComparer.Ordinal);
            List<RefDevice> named = grips.Where(g => g.Names.Any(n => DeviceCatalog.Normalize(n) == name && name.Length > 0)).ToList();
            if (named.Count != 1)
            {
                List<RefDevice> byParts = ByNameParts(catalog, probe.Name, grips, baseNames);
                if (byParts.Count == 1)
                    named = byParts;
            }
            if (named.Count == 1)
                grips = named;
            string hand = HandFromName(probe.ProductName + " " + probe.InstanceName);
            if (hand.Length > 0 && grips.Any(g => g.Hand == hand))
                grips = grips.Where(g => g.Hand == hand || g.Hand == "none" || g.Hand == "either" || g.Hand == "both" || g.Hand.Length == 0).ToList();
            // Grips told apart by their inputs only when all are of the base's maker (none on an adapter of another maker).
            Func<List<RefDevice>, bool> comparable = list => named.Count != 1 &&
                list.All(g => !g.IsGrip || bases.Count == 0 || bases.Any(x => string.Equals(g.Vendor, x.Vendor, StringComparison.OrdinalIgnoreCase)));
            Func<RefDevice, RefDevice> baseFor = m => m == null || !m.IsGrip ? null
                : bases.FirstOrDefault(x => string.Equals(m.Base, x.Id, StringComparison.OrdinalIgnoreCase) || m.FitsBases.Any(f => string.Equals(f, x.Id, StringComparison.OrdinalIgnoreCase))) ?? catalog.BaseOf(m);

            // (2.7.16) A part of the name that several grips report ("+ JGRIP-F16": the ViperAce and the ViperAce EX): only
            // those, the one whose axes fit what the device reports first and the others offered. WinWing's bases split
            // their buttons over four HID parts of 32 each, so the button count cannot tell them apart (it made the F-16
            // grip a CarrierAce F/A-18 grip).
            List<RefDevice> family = GripFamily(probe.Name, allGrips, baseNames);
            if (family.Count > 1)
            {
                List<RefDevice> ordered = family.OrderByDescending(g => AxesExplained(g, probe, catalog))
                    .ThenBy(g => AxisCount(g, catalog)).ThenBy(g => g.Id, StringComparer.Ordinal).ToList();
                match.Model = ordered[0];
                match.BaseModel = baseFor(ordered[0]);
                match.Choices = ordered;
                match.Method = "name";
                match.Reason = "the name names " + family.Count + " grips; the one whose axes fit what it reports (" + Describe(probe) + ") first, pick yours if it is another";
                return match;
            }

            // The stock product of a base that also takes other grips (Thrustmaster's Warthog stick on its base, which
            // also takes the F/A-18C and F-16C grips with the same USB id and name): shown first, the grips offered.
            List<RefDevice> stock = candidates.Where(c => !c.IsGrip && c.Kind != "base" && c.Names.Any(n => DeviceCatalog.Normalize(n) == name && name.Length > 0)).ToList();
            if (stock.Count == 0 && method == "vidpid")
                stock = candidates.Where(c => !c.IsGrip && c.Kind != "base").ToList();
            if (stock.Count == 1 && grips.Count > 0)
            {
                List<RefDevice> all = stock.Concat(grips).Distinct().ToList();
                List<RefDevice> fitting = comparable(all) ? BestBySignature(all, probe, catalog) : new List<RefDevice>();
                RefDevice shown = fitting.Count == 1 ? fitting[0] : stock[0];
                match.Model = shown;
                match.BaseModel = baseFor(shown);
                match.Method = fitting.Count == 1 ? "signature" : method;
                match.Reason = fitting.Count == 1 ? "told apart from " + all.Count + " models by the inputs it reports (" + Describe(probe) + ")"
                    : Reason(method, vidPid) + "; " + grips.Count + " other grip(s) report the same, pick yours if it is one of them";
                match.Choices = fitting.Count == 1 ? new List<RefDevice>() : all;
                return match;
            }
            if (grips.Count > 1)
            {
                List<RefDevice> fitting = comparable(grips) ? BestBySignature(grips, probe, catalog) : new List<RefDevice>();
                if (fitting.Count == 1)
                {
                    match.Model = fitting[0];
                    match.BaseModel = baseFor(fitting[0]);
                    match.Method = "signature";
                    match.Reason = "told apart from " + grips.Count + " grips by the inputs it reports (" + Describe(probe) + ")";
                    return match;
                }
                match.Choices = (fitting.Count > 1 ? fitting.Concat(grips.Except(fitting)) : grips).Distinct().ToList();
                // (2.7.7) The base the device's name names first (Orion 1 and Orion 2 with F/A-18 handles share 4098:BE62);
                // its own grips first.
                RefDevice namedBase = bases.FirstOrDefault(x => x.Names.Any(n => DeviceCatalog.Normalize(n) == name && name.Length > 0));
                match.BaseModel = namedBase ?? bases.FirstOrDefault() ?? catalog.BaseOf(grips[0]);
                if (namedBase != null)
                    match.Choices = match.Choices.OrderByDescending(g => string.Equals(g.Base, namedBase.Id, StringComparison.OrdinalIgnoreCase) || g.FitsBases.Contains(namedBase.Id, StringComparer.OrdinalIgnoreCase) ? 1 : 0).ToList();
                match.Method = "choice";
                match.Reason = grips.Count + " grips fit this base; pick the one on it";
                return match;
            }
            if (grips.Count == 1)
            {
                match.Model = grips[0];
                match.BaseModel = baseFor(grips[0]);
                match.Method = named.Count == 1 ? "exact" : method;
                match.Reason = Reason(match.Method, vidPid);
                return match;
            }

            // Several models with one USB id (V2/V3 of a product): exact product name, inputs, then confidence decide.
            List<RefDevice> ranked = candidates
                .OrderByDescending(c => c.Names.Any(n => DeviceCatalog.Normalize(n) == name && name.Length > 0) ? 1 : 0)
                .ThenByDescending(c => SignatureScore(c, probe, catalog))
                .ThenByDescending(c => ConfidenceRank(c.Confidence))
                .ThenByDescending(c => c.Controls.Count(x => x.Input.Length > 0))
                .ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
            match.Model = ranked[0];
            match.BaseModel = catalog.BaseOf(ranked[0]);
            match.Method = method;
            match.Reason = Reason(method, vidPid) + (ranked.Count > 1 ? " (" + ranked.Count + " models share it; best fit)" : string.Empty);
            return match;
        }

        // The grips one part of a "+"-joined name names (not a base's name), when more than one grip reports that part.
        public static List<RefDevice> GripFamily(string deviceName, List<RefDevice> grips, HashSet<string> baseNames)
        {
            List<string> parts = DeviceMatchRules.NameParts(deviceName).Where(p => baseNames == null || !baseNames.Contains(p)).ToList();
            if (parts.Count < 2)
                return new List<RefDevice>();
            foreach (string part in parts)
            {
                List<RefDevice> hits = grips.Where(g => g.Combines.Count == 0 && g.Names.Any(n => DeviceCatalog.Normalize(n) == part)).Distinct().ToList();
                if (hits.Count > 1)
                    return hits;
            }
            return new List<RefDevice>();
        }

        // The grip's (and its base's) axes the device reports, less those it does not report. Not "all or nothing": a
        // grip lists an axis slot of another base too (the ViperAce's pinky paddle is the second slider on a MOZA AB9).
        private static int AxesExplained(RefDevice grip, DeviceProbe probe, DeviceCatalog catalog)
        {
            if (probe == null || probe.Axes == null)
                return 0;
            List<string> axes = GripSignature(grip, catalog).Axes ?? new List<string>();
            HashSet<string> reported = new HashSet<string>(probe.Axes.Select(a => (a ?? string.Empty).ToUpperInvariant()));
            return axes.Count(reported.Contains) - axes.Count(a => !reported.Contains(a));
        }

        private static int AxisCount(RefDevice grip, DeviceCatalog catalog)
        {
            return (GripSignature(grip, catalog).Axes ?? new List<string>()).Count;
        }

        private static DeviceSignature GripSignature(RefDevice grip, DeviceCatalog catalog)
        {
            RefDevice baseModel = catalog == null ? null : catalog.BaseOf(grip);
            return DeviceSignature.Of(grip.AllControls.Concat(baseModel == null ? Enumerable.Empty<RefControl>() : baseModel.AllControls).Select(c => c.Input));
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DeviceCatalog, Dictionary<string, string>> claimedCache =
            new System.Runtime.CompilerServices.ConditionalWeakTable<DeviceCatalog, Dictionary<string, string>>();

        private static Dictionary<string, string> ClaimedOf(DeviceCatalog catalog)
        {
            return claimedCache.GetValue(catalog, c => DeviceMatchRules.ClaimedVids(c.Devices.Where(d => d.Origin == "catalog"), d => d.Vendor, d => d.VidPids));
        }

        // The grips a "+"-joined device name names (one per part); two or more = the catalog's entry combining them.
        public static List<RefDevice> ByNameParts(DeviceCatalog catalog, string deviceName, List<RefDevice> grips, HashSet<string> baseNames)
        {
            List<string> parts = DeviceMatchRules.NameParts(deviceName);
            if (parts.Count < 2)
                return new List<RefDevice>();
            List<RefDevice> single = grips.Where(g => g.Combines.Count == 0).ToList();
            List<RefDevice> hits = new List<RefDevice>();
            foreach (string part in parts.Where(p => baseNames == null || !baseNames.Contains(p)))
            {
                List<RefDevice> partHits = single.Where(g => g.Names.Any(n => DeviceCatalog.Normalize(n) == part)).ToList();
                if (partHits.Count == 1 && !hits.Contains(partHits[0]))
                    hits.Add(partHits[0]);
            }
            if (hits.Count <= 1)
                return hits;
            HashSet<string> ids = new HashSet<string>(hits.Select(h => h.Id), StringComparer.OrdinalIgnoreCase);
            return catalog.Devices.Where(k => k.Combines.Count == ids.Count && k.Combines.All(ids.Contains)).Take(1).ToList();
        }

        private static string Reason(string method, string vidPid)
        {
            switch (method)
            {
                case "exact": return "USB id " + vidPid + " and product name";
                case "vidpid": return "USB id " + vidPid;
                case "name": return "product name";
                case "partial": return "part of the product name";
                default: return method;
            }
        }

        private static string Describe(DeviceProbe probe)
        {
            List<string> parts = new List<string>();
            if (probe.Buttons >= 0)
                parts.Add(probe.Buttons + " buttons");
            if (probe.Hats >= 0)
                parts.Add(probe.Hats + " hats");
            if (probe.Axes != null)
                parts.Add(probe.Axes.Count + " axes");
            return string.Join(", ", parts);
        }

        private static bool NameEquals(string catalogName, string name, string instance)
        {
            string n = DeviceCatalog.Normalize(catalogName);
            return n.Length > 0 && (n == name || n == instance);
        }

        // The grips whose inputs fit what the device reports, the closest first: a grip fits when its highest button
        // (with the base's own buttons) is not above the device's buttons, its hats not above the device's hats and its
        // axes all present. Closest = fewest buttons the device has beyond the grip's. Only grips with known numbers
        // can be told apart; when the closest is not unique all fitting ones are returned.
        public static List<RefDevice> BestBySignature(List<RefDevice> grips, DeviceProbe probe, DeviceCatalog catalog)
        {
            if (probe == null || (probe.Buttons < 0 && probe.Axes == null && probe.Hats < 0))
                return new List<RefDevice>();
            List<KeyValuePair<RefDevice, int>> fits = new List<KeyValuePair<RefDevice, int>>();
            foreach (RefDevice grip in grips)
            {
                RefDevice baseModel = catalog == null ? null : catalog.BaseOf(grip);
                IEnumerable<RefControl> controls = grip.AllControls.Concat(baseModel == null ? Enumerable.Empty<RefControl>() : baseModel.AllControls);
                if (!controls.Any(c => c.Input.Length > 0))
                    continue;
                int distance;
                if (Fits(DeviceSignature.Of(controls.Select(c => c.Input)), probe, out distance))
                    fits.Add(new KeyValuePair<RefDevice, int>(grip, distance));
            }
            if (fits.Count == 0)
                return new List<RefDevice>();
            int best = fits.Min(f => f.Value);
            List<RefDevice> closest = fits.Where(f => f.Value == best).Select(f => f.Key).ToList();
            return closest.Count == 1 ? closest : fits.OrderBy(f => f.Value).Select(f => f.Key).ToList();
        }

        // Fit of one model to the probe for ranking (higher = better; 0 = unknown, negative = does not fit).
        public static int SignatureScore(RefDevice model, DeviceProbe probe, DeviceCatalog catalog)
        {
            RefDevice baseModel = catalog == null ? null : catalog.BaseOf(model);
            IEnumerable<RefControl> controls = model.AllControls.Concat(baseModel == null ? Enumerable.Empty<RefControl>() : baseModel.AllControls);
            if (!controls.Any(c => c.Input.Length > 0) || probe == null)
                return 0;
            int distance;
            return Fits(DeviceSignature.Of(controls.Select(c => c.Input)), probe, out distance) ? 1000 - Math.Min(distance, 999) : -1;
        }

        public static bool Fits(DeviceSignature signature, DeviceProbe probe, out int distance)
        {
            distance = 0;
            if (probe.Buttons >= 0)
            {
                if (signature.MaxButton > probe.Buttons)
                    return false;
                distance += probe.Buttons - signature.MaxButton;
            }
            if (probe.Hats >= 0)
            {
                if (signature.Hats > probe.Hats)
                    return false;
                distance += (probe.Hats - signature.Hats) * 2;
            }
            if (probe.Axes != null && signature.Axes != null)
            {
                HashSet<string> axes = new HashSet<string>(probe.Axes.Select(a => (a ?? string.Empty).ToUpperInvariant()));
                if (signature.Axes.Any(a => !axes.Contains(a)))
                    return false;
                distance += axes.Count - signature.Axes.Count;
            }
            return true;
        }

        // (2.7.7) The probe tells its inputs (axes, buttons or hats).
        public static bool ShapeKnown(DeviceProbe probe)
        {
            return probe != null && (probe.Buttons >= 0 || probe.Axes != null || probe.Hats >= 0);
        }

        // The probe reports exactly what the device reports (axes, buttons, hats; unknown counts match).
        public static bool ShapeIs(int[] reports, DeviceProbe probe)
        {
            if (reports == null || probe == null)
                return true;
            return (probe.Axes == null || probe.Axes.Count == reports[0]) && (probe.Buttons < 0 || probe.Buttons == reports[1]) && (probe.Hats < 0 || probe.Hats == reports[2]);
        }

        // The add-ons the probe's inputs fit: with axes only those that have axes (the MTP), without only those without (the
        // MTLP); their known button numbers within the probe's buttons.
        public static List<RefDevice> AddOnsByShape(List<RefDevice> addOns, DeviceProbe probe)
        {
            return addOns.Where(a => a.Combines.Count == 0).Where(a =>
            {
                if (probe.Axes != null && (probe.Axes.Count > 0) != (a.Axes.Count > 0))
                    return false;
                int maxButton = a.Signature.MaxButton;
                return probe.Buttons < 0 || maxButton <= 0 || maxButton <= probe.Buttons;
            }).ToList();
        }

        public static string HandFromName(string name)
        {
            string n = (name ?? string.Empty).Trim().ToLowerInvariant();
            if (Regex.IsMatch(n, @"^(l-|l\s)|\bleft\b"))
                return "left";
            if (Regex.IsMatch(n, @"^(r-|r\s)|\bright\b"))
                return "right";
            return string.Empty;
        }

        private static int ConfidenceRank(string confidence)
        {
            switch ((confidence ?? string.Empty).ToLowerInvariant())
            {
                case "high": return 3;
                case "medium": return 2;
                case "low": return 1;
                default: return 0;
            }
        }
    }
}
