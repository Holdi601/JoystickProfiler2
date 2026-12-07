using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using JoyPro.DeviceReference;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.7) The faults of the tester reports must not hide in other devices either: every catalog entry is run through
// detection as a synthetic device built from its own USB id and HID name, and must come back as itself (or, where the
// catalog cannot tell, as a question that offers it). Faults by kind: a base taken as a grip or a grip as a base, a
// panel or button box taken as a stick or throttle, a generic name matched by part of a name, a model of another maker
// for a claimed vendor id, a shared USB id without a name to tell the models apart, a combined set split into a part,
// a base with grips that does not ask for its grip, a grip without a base. Report: set JOYPRO_DB_SWEEP_OUT=<file>.
public sealed class DeviceDbSweep277Tests
{
    private static readonly DeviceCatalog Catalog = DeviceCatalog.Load(DeviceReferenceTests.ShippedCatalog);

    private static readonly HashSet<string> PanelKinds = new(StringComparer.OrdinalIgnoreCase) { "panel", "mfd", "other", "controller" };
    private static readonly HashSet<string> FlightKinds = new(StringComparer.OrdinalIgnoreCase) { "stick", "throttle", "hotas", "base", "yoke", "collective", "quadrant" };

    private static DeviceProbe Probe(string vidPid, string name) => new() { VidPid = vidPid, ProductName = name, InstanceName = name };

    private static string Inputs(RefDevice d) =>
        string.Join(",", d.AllControls.Select(c => c.Input).Where(i => !string.IsNullOrEmpty(i)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(i => i, StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void EveryCatalogDevice_IsDetectedAsItself_OrAskedFor()
    {
        Dictionary<string, List<string>> faults = new(StringComparer.Ordinal);
        void Fault(string kind, string text)
        {
            if (!faults.TryGetValue(kind, out List<string>? list))
                faults[kind] = list = [];
            list.Add(text);
        }
        int checkedDevices = 0, probes = 0, asked = 0, alike = 0;
        Dictionary<string, string> claimed = DeviceMatchRules.ClaimedVids(Catalog.Devices.Where(d => d.Origin == "catalog"), d => d.Vendor, d => d.VidPids);
        foreach (RefDevice d in Catalog.Devices.Where(d => d.Origin == "catalog").OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            if (d.VidPids.Count == 0 && d.Names.Count == 0)
                continue;
            checkedDevices++;
            List<RefDevice> grips = Catalog.GripsOf(d.Id);
            List<(string VidPid, string Name)> tries = [];
            foreach (string vp in d.VidPids.DefaultIfEmpty(string.Empty))
                tries.Add((vp, d.Names.FirstOrDefault() ?? string.Empty));
            foreach (string name in d.Names.Skip(1))
                tries.Add((d.VidPids.FirstOrDefault() ?? string.Empty, name));
            foreach ((string vp, string name) in tries)
            {
                probes++;
                DeviceProbe probe = Probe(vp, name);
                DeviceMatch match = DeviceIdentifier.Identify(Catalog, probe);
                string what = d.Id + " [" + vp + " '" + name + "'] -> " + (match.Model?.Id ?? "none") + " (" + match.Method + (match.BaseModel != null ? ", base " + match.BaseModel.Id : string.Empty) + ")";
                DeviceQuestion? question = DeviceChoices.Question(match, probe, Catalog);
                if (match.Model?.Id == d.Id)
                {
                    // A grip that reports for its base: the base's axes count with it (the match carries the base).
                    if (d.IsGrip && Catalog.Find(d.Base) != null && match.BaseModel == null)
                        Fault("grip-on-base inputs not counted", what);
                    continue;
                }
                // A base that takes grips: it asks for its grip, or names the grip the HID name / the stock grip.
                if (grips.Count > 0 && match.BaseModel?.Id == d.Id && (match.Model == null || grips.Any(g => g.Id == match.Model.Id)))
                    continue;
                if (d.Kind == "base" && question?.Kind == "grip" && question.Base?.Id == d.Id)
                    continue;
                // Bases of one name and the same inputs (FSSB R3 Lighting / Pro / Ultra): the grip is asked for, which
                // base it is changes nothing; its grips are offered.
                // A base of that name whose inputs are not documented (FSSB R3 PRO) counts as alike too.
                if (d.Kind == "base" && question?.Kind == "grip" && question.Base != null && question.Base.Names.Intersect(d.Names, StringComparer.OrdinalIgnoreCase).Any() &&
                    (Inputs(question.Base) == Inputs(d) || Inputs(d).Length == 0) && grips.All(g => question.Candidates.Any(c => c.Model?.Id == g.Id)))
                {
                    alike++;
                    continue;
                }
                // The catalog cannot tell (one USB id and name for several models): the user is asked, with this one.
                if (question != null && question.Candidates.Any(c => c.Model?.Id == d.Id))
                {
                    asked++;
                    continue;
                }
                if (match.Model == null)
                    Fault("not found", what);
                else if (!string.Equals(match.Model.Vendor, d.Vendor, StringComparison.OrdinalIgnoreCase) && !DeviceMatchRules.IsMixedVendor(d.Vendor) && !DeviceMatchRules.IsMixedVendor(match.Model.Vendor))
                    Fault("maker mismatch", what);
                else if (PanelKinds.Contains(d.Kind) && FlightKinds.Contains(match.Model.Kind))
                    Fault("panel as stick/throttle", what);
                else if (d.Kind == "base" && match.Model.IsGrip)
                    Fault("base as grip", what);
                else if (d.IsGrip && match.Model.Kind == "base")
                    Fault("grip as base", what);
                else if (d.Combines.Count > 0 && d.Combines.Contains(match.Model.Id, StringComparer.OrdinalIgnoreCase))
                    Fault("combined set split", what);
                else if (vp.Length > 0 && Catalog.Devices.Any(o => o.Id != d.Id && o.VidPids.Contains(vp, StringComparer.OrdinalIgnoreCase)))
                    Fault("shared USB id without tie-break", what);
                else
                    Fault("other model", what);
            }
            // A generic name never matches by part of a name (a "Rudder Pedals" device of an unknown maker).
            foreach (string name in d.Names.Where(DeviceMatchRules.IsGenericName))
            {
                probes++;
                DeviceMatch match = DeviceIdentifier.Identify(Catalog, Probe("FFFE:0001", "Acme " + name + " Mk2"));
                if (match.Model?.Id == d.Id)
                    Fault("generic name by part", d.Id + " ['Acme " + name + " Mk2'] -> " + match.Method);
            }
            // Another maker's vendor id never gives this maker's model, even with its exact name.
            string? foreignVid = claimed.Where(c => !string.Equals(c.Value, d.Vendor, StringComparison.OrdinalIgnoreCase)).Select(c => c.Key).OrderBy(v => v, StringComparer.Ordinal).FirstOrDefault();
            if (foreignVid != null && d.Names.Count > 0 && !DeviceMatchRules.IsMixedVendor(d.Vendor) && !d.VidPids.Any(v => DeviceMatchRules.VidOf(v) == foreignVid))
            {
                probes++;
                DeviceMatch match = DeviceIdentifier.Identify(Catalog, Probe(foreignVid + ":FFF1", d.Names[0]));
                if (match.Model?.Id == d.Id)
                    Fault("maker mismatch", d.Id + " [" + foreignVid + ":FFF1 '" + d.Names[0] + "'] accepted with another maker's vendor id");
            }
            // A base with several grips asks which one; every grip it offers fits it.
            if (d.Kind == "base" && grips.Count > 1 && d.VidPids.Count > 0)
            {
                DeviceProbe probe = Probe(d.VidPids[0], "Unnamed " + d.Kind);
                DeviceMatch match = DeviceIdentifier.Identify(Catalog, probe);
                DeviceQuestion? question = DeviceChoices.Question(match, probe, Catalog);
                string asks = question == null ? "no question" : question.Kind + " question: " + string.Join(", ", question.Candidates.Select(c => c.Model?.Id ?? "?"));
                RefDevice? named = match.BaseModel ?? question?.Base;
                // A base that reports with another base's USB id (the Rhino DIY kit runs the Rhino's electronics; the
                // Orion 1 base with the F/A-18 handle reports like the Orion 2): without a name that base is found and
                // all grips of this one are offered (the HID name, checked above, tells the bases apart).
                bool twin = named != null && named.Id != d.Id && d.VidPids.Any(v => named.VidPids.Contains(v, StringComparer.OrdinalIgnoreCase)) &&
                    grips.All(g => Catalog.GripsOf(named.Id).Any(o => o.Id == g.Id) || question?.Candidates.Any(c => c.Model?.Id == g.Id) == true);
                if (twin)
                    alike++;
                else if (match.BaseModel?.Id != d.Id && question?.Base?.Id != d.Id && question?.Candidates.Any(c => c.Model?.Id == d.Id) != true)
                    Fault("grip choice", d.Id + ": the base is not found by its USB id alone (" + (match.Model?.Id ?? "none") + ", " + asks + ")");
                else if (match.Model == null && question?.Kind != "grip" && question?.Candidates.Any(c => c.Model?.Id == d.Id) != true)
                    Fault("grip choice", d.Id + ": no grip question (" + (question?.Kind ?? "none") + ")");
                else if (question?.Kind == "grip" && grips.Any(g => !question.Candidates.Any(c => c.Model?.Id == g.Id)))
                    Fault("grip choice", d.Id + ": grips missing from the question: " + string.Join(", ", grips.Where(g => !question.Candidates.Any(c => c.Model?.Id == g.Id)).Select(g => g.Id)));
            }
        }
        // Every grip has a base that exists; every base it fits exists.
        foreach (RefDevice grip in Catalog.Devices.Where(d => d.Origin == "catalog" && (d.IsGrip || d.FitsBases.Count > 0)))
        {
            if (grip.IsGrip && Catalog.Find(grip.Base) == null)
                Fault("grip without base", grip.Id + ": base '" + grip.Base + "' not in the catalog");
            foreach (string b in grip.FitsBases.Where(b => Catalog.Find(b) == null))
                Fault("grip without base", grip.Id + ": fits '" + b + "' which is not in the catalog");
        }

        StringBuilder report = new();
        report.AppendLine("devices " + checkedDevices + ", probes " + probes + ", asked (several models, one id or name) " + asked + ", bases alike (grip asked) " + alike);
        foreach (KeyValuePair<string, List<string>> f in faults.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            report.AppendLine(f.Key + ": " + f.Value.Count);
            foreach (string line in f.Value)
                report.AppendLine("  " + line);
        }
        string? outFile = Environment.GetEnvironmentVariable("JOYPRO_DB_SWEEP_OUT");
        if (!string.IsNullOrWhiteSpace(outFile))
            File.WriteAllText(outFile, report.ToString());
        Assert.True(checkedDevices > 350, report.ToString());
        Assert.True(faults.Count == 0, report.ToString());
    }
}
