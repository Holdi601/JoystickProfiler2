using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using JoyPro.DeviceReference;

namespace JoyPro.Engine
{
    // (2.7.7) Checks over every shipped device layout (tools for the maintainers, not in the GUI):
    //   layout callouts --rearrange-shipped <out folder> [--only <text>] [--keep-pins]
    //       arranges every shipped sheet anew (the user's placements of the sheet kept: pinned tables, bent lines) and
    //       writes each sheet as <out folder>\<layout file name> (the callouts object only) to be put into the files.
    //   layout callouts --sweep-photos <folder with downloaded photos> --out <folder> [--only <text>]
    //       renders every shipped layout on its own photo (found by its SHA-256 in the folder), light and dark, with
    //       long sample names, and reports per layout: names that do not fit, cut key names, gaps in grouped tables,
    //       a white photo block on the dark page, overlaps, lines outside the photo or without a table, and controls
    //       in "Other controls" the layout keeps a likely spot for. sweep.tsv + one PNG per layout and theme.
    internal static partial class Program
    {
        // A sheet with crossing lines: two neighbouring tables of one column swap places (both held there, the rest
        // arranged around them) while that gives fewer crossings and shared tracks and stays clean (maintainer time).
        private static CalloutSheet Untangle(DeviceSchematic schematic, IDictionary<string, double[]> markers, double pw, double ph, CalloutSheet sheet, ref CalloutCheck check)
        {
            for (int round = 0; round < 8; round++)
            {
                bool better = false;
                List<CalloutTable> order = sheet.Tables.Where(t => !t.Pinned).OrderBy(t => Math.Round(t.X)).ThenBy(t => t.Y).ToList();
                for (int n = 0; n < order.Count * order.Count && !better; n++)
                {
                    int i = n / order.Count, j = n % order.Count;
                    if (j <= i || Math.Abs(order[i].X - order[j].X) > 1)
                        continue;
                    CalloutSheet trial = sheet.Clone();
                    CalloutTable a = trial.Table(order[i].Id), b = trial.Table(order[j].Id);
                    double aTop = a.Y, bBottom = b.Y + trial.HeightOf(b);
                    if (j == i + 1)
                    {
                        double gap = Math.Max(0, b.Y - (a.Y + trial.HeightOf(a)));
                        b.Y = aTop;
                        a.Y = aTop + trial.HeightOf(b) + gap;
                    }
                    else
                    {
                        b.Y = aTop;
                        a.Y = bBottom - trial.HeightOf(a);
                    }
                    a.Pinned = b.Pinned = true;
                    CalloutSheet arranged = CalloutLayouter.Arrange(schematic, markers, pw, ph, trial);
                    foreach (CalloutTable t in arranged.Tables)
                        t.Pinned = sheet.Table(t.Id)?.Pinned ?? false;
                    CalloutCheck c = CalloutLayouter.Check(arranged);
                    if (c.Ok && c.Crossings + 2 * c.Shared < check.Crossings + 2 * check.Shared)
                    {
                        sheet = arranged;
                        check = c;
                        better = true;
                    }
                }
                if (!better)
                    break;
            }
            return sheet;
        }

        // keepPins (2.7.7, --keep-pins): the sheet arranged on its own placements only (pinned tables and bent lines kept,
        // new tables placed around them); the other arrangements are tried only when that one is not clean.
        private static int RearrangeShipped(string outDir, string only, bool keepPins = false)
        {
            Directory.CreateDirectory(outDir);
            DeviceCatalog catalog = LoadReferenceCatalog();
            string folder = DevicePhotoDb.LayoutFolderOf(DeviceCatalog.CatalogFolder(MainStructure.PROGPATH));
            int done = 0, before = 0, after = 0;
            foreach (string file in Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                if (only.Length > 0 && Path.GetFileName(file).IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                DeviceLayoutSet set;
                try
                {
                    set = DeviceLayoutSet.Parse(File.ReadAllText(file, Encoding.UTF8), file);
                }
                catch (Exception)
                {
                    continue;
                }
                RefDevice model = catalog.Find(set.Model);
                // (a new set carries an empty sheet with the photo's size: it gets its first arrangement here)
                if (model == null || set.Callouts == null || (set.Callouts.Tables.Count == 0 && set.Markers.Count == 0))
                    continue;
                DeviceSchematic schematic = SchematicBuilder.Build(model, catalog.BaseOf(model));
                CalloutCheck old = CalloutLayouter.Check(set.Callouts);
                CalloutSheet sheet = CalloutLayouter.Arrange(schematic, set.Markers, set.Callouts.PictureWidth, set.Callouts.PictureHeight, set.Callouts);
                CalloutCheck now = CalloutLayouter.Check(sheet);
                if (keepPins && !now.Ok)
                {
                    // A pinned table that got rows (a knob's push) may no longer fit where it was put: only the tables
                    // whose rows changed lose their pin and their bent line, the others stay.
                    List<CalloutTable> rebuilt = CalloutLayouter.BuildTables(schematic, set.Markers, set.Callouts.PictureWidth, set.Callouts.PictureHeight, set.Callouts.Ungrouped, set.Callouts.Grids);
                    CalloutSheet partial = set.Callouts.Clone();
                    foreach (CalloutTable t in partial.Tables)
                    {
                        CalloutTable now2 = rebuilt.FirstOrDefault(x => string.Equals(x.Id, t.Id, StringComparison.OrdinalIgnoreCase));
                        if (now2 != null && now2.Rows.Count == t.Rows.Count)
                            continue;
                        t.Pinned = false;
                        foreach (CalloutLine l in partial.Lines.Where(l => string.Equals(l.Table, t.Id, StringComparison.OrdinalIgnoreCase)))
                            l.Manual = false;
                    }
                    CalloutSheet kept = CalloutLayouter.Arrange(schematic, set.Markers, set.Callouts.PictureWidth, set.Callouts.PictureHeight, partial);
                    CalloutCheck keptCheck = CalloutLayouter.Check(kept);
                    if (keptCheck.Ok)
                    {
                        sheet = kept;
                        now = keptCheck;
                    }
                    else
                    {
                        Console.WriteLine("  " + Path.GetFileName(file) + ": its placements do not hold (" + keptCheck + "), arranged anew");
                    }
                }
                if (keepPins && now.Ok)
                {
                    before += old.Ok ? 0 : 1;
                    File.WriteAllText(Path.Combine(outDir, Path.GetFileName(file)), sheet.ToJson(), new UTF8Encoding(false));
                    done++;
                    continue;
                }
                // The pinned tables of the old sheet may not suit tables that changed shape (a keypad that became a
                // grouped list): a fresh arrangement is kept when it is clean and has fewer crossings.
                CalloutSheet unpinned = set.Callouts.Clone();
                foreach (CalloutTable t in unpinned.Tables)
                    t.Pinned = false;
                // (the grids the layout defines stay: CalloutSheet.Grids)
                CalloutSheet fresh = CalloutLayouter.Arrange(schematic, set.Markers, set.Callouts.PictureWidth, set.Callouts.PictureHeight, null, set.Callouts.Grids);
                foreach (CalloutSheet other in new[]
                {
                    fresh,
                    CalloutLayouter.Arrange(schematic, set.Markers, set.Callouts.PictureWidth, set.Callouts.PictureHeight, unpinned),
                    CalloutLayouter.Arrange(schematic, set.Markers, set.Callouts.PictureWidth, set.Callouts.PictureHeight, fresh)
                })
                {
                    CalloutCheck otherCheck = CalloutLayouter.Check(other);
                    if (otherCheck.Ok && (!now.Ok || otherCheck.Crossings + 2 * otherCheck.Shared < now.Crossings + 2 * now.Shared))
                    {
                        sheet = other;
                        now = otherCheck;
                    }
                }
                if (now.Ok && (now.Crossings > 4 || now.Shared > 0))
                    sheet = Untangle(schematic, set.Markers, set.Callouts.PictureWidth, set.Callouts.PictureHeight, sheet, ref now);
                before += old.Ok ? 0 : 1;
                after += now.Ok ? 0 : 1;
                File.WriteAllText(Path.Combine(outDir, Path.GetFileName(file)), sheet.ToJson(), new UTF8Encoding(false));
                done++;
                if (!now.Ok)
                    Console.WriteLine("  " + Path.GetFileName(file) + ": " + now);
            }
            Console.WriteLine("Arranged " + done.ToString(CultureInfo.InvariantCulture) + " shipped sheets; not ok before " + before.ToString(CultureInfo.InvariantCulture) +
                              ", after " + after.ToString(CultureInfo.InvariantCulture) + ".");
            return 0;
        }

        // Long names like the real ones ("Countermeasure dispenser: program select"), deterministic per input.
        private static readonly string[] SweepNames =
        {
            "Weapon release", "Countermeasure dispenser: program select", "Target management switch: designate",
            "Speed brake retract", "Radio 1: push to talk", "Autopilot altitude hold engage", "Anti-collision lights",
            "Display management switch: HUD", "Trim nose down", "Landing gear warning silence", "Master arm on/off",
            "Nosewheel steering and air refuel disconnect", "Flaps", "Engine 1 fuel flow override", "IFF check"
        };

        private static int SweepPhotos(string photoDir, string outDir, string only)
        {
            Directory.CreateDirectory(outDir);
            DeviceCatalog catalog = LoadReferenceCatalog();
            string catalogFolder = DeviceCatalog.CatalogFolder(MainStructure.PROGPATH);
            string folder = DevicePhotoDb.LayoutFolderOf(catalogFolder);
            Dictionary<string, string> bySha = PhotoIndex(photoDir, Path.Combine(outDir, "sha-index.tsv"));
            StringBuilder tsv = new StringBuilder();
            tsv.AppendLine("layout\tmodel\tphoto\toverflow\tcutNames\tgridGaps\twhiteDark\toverlaps\tlinesOutside\tlinesWithoutTable\tknownWithoutLine\totherWithCandidate\tspots\tinputs\tlinesOverControls\tdetails");
            int layouts = 0, rendered = 0, missing = 0, unreadable = 0;
            foreach (string file in Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                if (only.Length > 0 && Path.GetFileName(file).IndexOf(only, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                DeviceLayoutSet set;
                try
                {
                    set = DeviceLayoutSet.Parse(File.ReadAllText(file, Encoding.UTF8), file);
                }
                catch (Exception)
                {
                    continue;
                }
                RefDevice model = catalog.Find(set.Model);
                if (model == null || set.PhotoKind == "lineart" || set.PhotoSha256.Length == 0 || set.Markers.Count == 0)
                    continue;
                layouts++;
                string photo;
                if (!bySha.TryGetValue(set.PhotoSha256.ToLowerInvariant(), out photo))
                {
                    missing++;
                    tsv.AppendLine(Path.GetFileName(file) + "\t" + model.Id + "\t(no local photo)");
                    continue;
                }
                DeviceSchematic schematic = SchematicBuilder.Build(model, catalog.BaseOf(model));
                CalloutSheet sheet = set.Callouts != null && set.Callouts.Tables.Count > 0 ? set.Callouts : null;
                List<string> details = new List<string>();
                Image raw;
                try
                {
                    raw = Image.FromFile(photo);
                }
                catch (Exception)
                {
                    // (a format GDI+ cannot read, WebP/AVIF: the app converts those; here it is counted as not readable)
                    unreadable++;
                    tsv.AppendLine(Path.GetFileName(file) + "	" + model.Id + "	(photo not readable here: " + Path.GetFileName(photo) + ")");
                    continue;
                }
                using (raw)
                {
                    if (sheet == null)
                        sheet = CalloutLayouter.Arrange(schematic, set.Markers, raw.Width, raw.Height, null);
                    int overflow = 0, white = 0;
                    Func<string, int, string> text = (input, column) => column > 0 || string.IsNullOrEmpty(input) ? string.Empty
                        : SweepNames[Math.Abs(StableHash(input)) % SweepNames.Length];
                    foreach (bool dark in new[] { false, true })
                    {
                        EngineCalloutRenderer.Overflow = new List<string>();
                        using (Bitmap picture = EngineCalloutRenderer.LoadPicture(set, sheet, photo, dark, new List<string>()))
                        {
                            CalloutRenderOptions options = EngineLayoutRenderer.CalloutOptions(new LayoutVisualOptions { LightStyle = !dark, PrintWidth = 2400 }, "DCS World", "Sweep", model.Name);
                            options.Dark = dark;
                            using (Bitmap png = EngineCalloutRenderer.Render(sheet, picture, text, options))
                            {
                                string target = Path.Combine(outDir, model.Vendor.Length > 0 ? Safe(model.Vendor) : "other", Path.GetFileNameWithoutExtension(file) + (dark ? "-dark" : "-light") + ".png");
                                Directory.CreateDirectory(Path.GetDirectoryName(target));
                                png.Save(target, ImageFormat.Png);
                            }
                            if (dark && picture != null)
                            {
                                using (Bitmap shown = EngineCalloutRenderer.KeyedForDark(picture))
                                    white = LightBorder(shown ?? picture) > 0.5 ? 1 : 0;
                            }
                        }
                        overflow += EngineCalloutRenderer.Overflow.Count;
                        foreach (string o in EngineCalloutRenderer.Overflow.Distinct().Take(3))
                            details.Add((dark ? "dark" : "light") + " overflow: " + o);
                        EngineCalloutRenderer.Overflow = null;
                    }
                    rendered++;
                    // Key names cut short: a grid row's label must hold its part's name in full.
                    Dictionary<string, SchematicMarker> parts = schematic.Markers.ToDictionary(m => m.Id, m => m, StringComparer.OrdinalIgnoreCase);
                    int cut = 0;
                    foreach (CalloutTable t in sheet.Tables.Where(t => t.Grid))
                    {
                        foreach (CalloutRow r in t.Rows)
                        {
                            SchematicMarker m;
                            if (r.Part.Length == 0 || !parts.TryGetValue(r.Part, out m))
                                continue;
                            string name = (m.Short ?? string.Empty).Trim().Length > 0 ? m.Short.Trim() : CalloutLayouter.PartTitle(m);
                            if (!r.Label.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                            {
                                cut++;
                                details.Add("cut name: '" + r.Label + "' (" + name + ")");
                            }
                        }
                    }
                    // Gaps in grouped tables: cells of a grid without a key line.
                    int gaps = 0;
                    foreach (CalloutTable t in sheet.Tables.Where(t => t.IsGrid))
                    {
                        int lines = sheet.BodyRows(t) * Math.Max(1, t.Columns), used = t.VisibleRows().Count;
                        if (lines - used > Math.Max(2, lines * 0.25))
                        {
                            gaps++;
                            details.Add("grid gaps: " + t.Title + " (" + used + " of " + lines + " cells)");
                        }
                    }
                    CalloutCheck check = CalloutLayouter.Check(sheet);
                    int outside = 0, orphan = 0, unlinked = 0;
                    foreach (CalloutLine l in sheet.Lines)
                    {
                        if (sheet.Table(l.Table) == null)
                        {
                            orphan++;
                            continue;
                        }
                        double[] p = l.Points[0];
                        if (p[0] < sheet.PictureX - 1 || p[0] > sheet.PictureX + sheet.PictureWidth + 1 || p[1] < sheet.PictureY - 1 || p[1] > sheet.PictureY + sheet.PictureHeight + 1)
                            outside++;
                    }
                    foreach (CalloutTable t in sheet.Tables.Where(t => t.Known && !t.NoLine && sheet.LineOf(t.Id) == null))
                    {
                        unlinked++;
                        details.Add("no line: " + t.Title);
                    }
                    if (check.Overlaps > 0)
                        details.Add(check.ToString());
                    // Controls listed under "Other controls" that the layout keeps a likely spot for (to look at).
                    List<string> other = sheet.Tables.Where(t => !t.Known && t.Parts.Any(p => set.Candidates.ContainsKey(p)))
                        .Select(t => t.Title).ToList();
                    foreach (string o in other)
                        details.Add("other with a likely spot: " + o);
                    // (2.7.7) lines over another control (and the name printed beside it)
                    List<string> overs = CalloutLayouter.LinesOverSpots(sheet, 0.02);
                    foreach (string o in overs)
                        details.Add("line over: " + o);
                    int inputs = model.AllControls.Concat(catalog.BaseOf(model)?.AllControls ?? new List<RefControl>()).Select(c => c.Input).Where(i => i.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                    int spotted = sheet.Tables.Where(t => t.Known).SelectMany(t => t.Rows).Select(r => r.Input).Where(i => i.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                    tsv.AppendLine(string.Join("\t", new[]
                    {
                        Path.GetFileName(file), model.Id, Path.GetFileName(photo), overflow.ToString(CultureInfo.InvariantCulture), cut.ToString(CultureInfo.InvariantCulture),
                        gaps.ToString(CultureInfo.InvariantCulture), white.ToString(CultureInfo.InvariantCulture), check.Overlaps.ToString(CultureInfo.InvariantCulture),
                        outside.ToString(CultureInfo.InvariantCulture), orphan.ToString(CultureInfo.InvariantCulture), unlinked.ToString(CultureInfo.InvariantCulture),
                        other.Count.ToString(CultureInfo.InvariantCulture), spotted.ToString(CultureInfo.InvariantCulture), inputs.ToString(CultureInfo.InvariantCulture),
                        overs.Count.ToString(CultureInfo.InvariantCulture), string.Join(" | ", details.Distinct())
                    }));
                }
            }
            File.WriteAllText(Path.Combine(outDir, "sweep.tsv"), tsv.ToString(), new UTF8Encoding(false));
            Console.WriteLine("Photo layouts " + layouts.ToString(CultureInfo.InvariantCulture) + ", rendered " + rendered.ToString(CultureInfo.InvariantCulture) +
                              ", no local photo " + missing.ToString(CultureInfo.InvariantCulture) + ", not readable " + unreadable.ToString(CultureInfo.InvariantCulture) + ". " + Path.Combine(outDir, "sweep.tsv"));
            return 0;
        }

        private static double LightBorder(Bitmap image)
        {
            using (Bitmap copy = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(copy))
                    g.DrawImage(image, 0, 0, image.Width, image.Height);
                BitmapData data = copy.LockBits(new Rectangle(0, 0, copy.Width, copy.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    byte[] px = new byte[data.Stride * copy.Height];
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
                    return PhotoBackdrop.LightBorderShare(px, copy.Width, copy.Height, data.Stride);
                }
                finally
                {
                    copy.UnlockBits(data);
                }
            }
        }

        // SHA-256 of every file in a folder (kept in a small index file between runs).
        private static Dictionary<string, string> PhotoIndex(string dir, string indexFile)
        {
            Dictionary<string, string> index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> cached = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(indexFile))
            {
                foreach (string line in File.ReadAllLines(indexFile))
                {
                    string[] parts = line.Split('\t');
                    if (parts.Length == 3)
                        cached[parts[0] + "|" + parts[1]] = parts[2];
                }
            }
            StringBuilder written = new StringBuilder();
            using (System.Security.Cryptography.SHA256 hash = System.Security.Cryptography.SHA256.Create())
            {
                // (several folders: separated by ';')
                foreach (string file in dir.Split(';').Where(d => d.Trim().Length > 0 && Directory.Exists(d.Trim())).SelectMany(d => Directory.GetFiles(d.Trim(), "*", SearchOption.AllDirectories)))
                {
                    FileInfo info = new FileInfo(file);
                    string key = file + "|" + info.Length.ToString(CultureInfo.InvariantCulture);
                    string sha;
                    if (!cached.TryGetValue(key, out sha))
                    {
                        using (FileStream stream = File.OpenRead(file))
                            sha = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
                    }
                    written.AppendLine(file + "\t" + info.Length.ToString(CultureInfo.InvariantCulture) + "\t" + sha);
                    // A converted copy (WebP -> PNG) named by the original's SHA-256 stands for the original.
                    string stem = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    if (stem.Length == 64 && stem.All(Uri.IsHexDigit) && !file.EndsWith(".img", StringComparison.OrdinalIgnoreCase))
                        index[stem] = file;
                    else if (!index.ContainsKey(sha))
                        index[sha] = file;
                }
            }
            File.WriteAllText(indexFile, written.ToString(), new UTF8Encoding(false));
            return index;
        }

        private static int StableHash(string text)
        {
            unchecked
            {
                int h = 17;
                foreach (char c in text ?? string.Empty)
                    h = h * 31 + c;
                return h == int.MinValue ? 0 : h;
            }
        }

        private static string Safe(string name)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in name.ToLowerInvariant())
                b.Append(char.IsLetterOrDigit(c) ? c : '-');
            return b.ToString();
        }
    }
}
