using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using JoyPro.DeviceReference;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views.Controls;
using Xunit;

namespace JoyPro.Gui.Tests;

// (2.7.7) A device shown on its original photo keeps its function tables (a Warthog user: the tables vanished when he
// used the maker's photo). Every catalog model with a photo: on a photo JoyPro has the controls' spots for, the tables
// stand on it with their lines; on any other photo they stand beside it, numbered, with a small JoyPro drawing that
// carries the numbers at the controls (CalloutBeside) - never a photo without tables, never guessed marks on a photo.
public sealed class PhotoTablesTests
{
    [Fact]
    public void EveryDeviceWithAPhoto_KeepsItsTables_OnOrBesideThePhoto()
    {
        string catalogFolder = DeviceReferenceTests.ShippedCatalog;
        DeviceCatalog catalog = DeviceCatalog.Load(catalogFolder);
        List<DeviceLayoutSet> curated = DeviceLayoutSet.LoadFolder(DevicePhotoDb.LayoutFolderOf(catalogFolder), null);
        List<string> problems = [];
        int onPhoto = 0, beside = 0, models = 0;
        foreach (RefDevice model in catalog.Devices.Where(d => d.Origin == "catalog" && DevicePhotoDb.UsablePhotos(d).Count > 0))
        {
            RefDevice? baseModel = catalog.BaseOf(model);
            if (!model.AllControls.Concat(baseModel?.AllControls ?? []).Any())
                continue;
            models++;
            DeviceSchematic drawing = SchematicBuilder.Build(model, baseModel);
            Dictionary<string, double[]> spots = drawing.Markers.ToDictionary(m => m.Id, m => new[] { m.X, m.Y }, StringComparer.OrdinalIgnoreCase);
            CalloutSheet onDrawing = CalloutLayouter.Arrange(drawing, spots, drawing.Width, drawing.Height, null);
            if (onDrawing.Tables.Count == 0)
            {
                // Nothing to list (a model whose controls JoyPro does not know yet): nothing can vanish either.
                if (model.AllControls.Concat(baseModel?.AllControls ?? []).Any(c => c.Input.Length > 0))
                    problems.Add(model.Id + ": inputs known but no table on JoyPro's drawing");
                continue;
            }
            foreach (DevicePhoto photo in DevicePhotoDb.UsablePhotos(model))
            {
                DeviceLayoutSet? known = curated.FirstOrDefault(s => string.Equals(s.Model, model.Id, StringComparison.OrdinalIgnoreCase) && s.PhotoKind != "lineart" &&
                                                                     s.Markers.Count > 0 && photo.Sha256.Length > 0 && string.Equals(s.PhotoSha256, photo.Sha256, StringComparison.OrdinalIgnoreCase));
                if (known != null)
                {
                    // (a shipped set with an empty sheet is arranged anew, like the Layout page and the engine do)
                    CalloutSheet sheet = known.Callouts is { Tables.Count: > 0 } ? known.Callouts : CalloutLayouter.Arrange(drawing, known.Markers, 1000, 1000, null);
                    if (sheet.Tables.Count == 0)
                        problems.Add(model.Id + " " + photo.View + ": a photo with spots but no table");
                    if (sheet.Tables.Any(t => t.Known) && sheet.Lines.Count == 0)
                        problems.Add(model.Id + " " + photo.View + ": tables on the photo without lines");
                    onPhoto++;
                    continue;
                }
                CalloutSheet besideSheet = CalloutBeside.Arrange(onDrawing, 1600, 1200);
                beside++;
                string where = model.Id + " " + photo.View + " (beside): ";
                if (besideSheet.Tables.Count != onDrawing.Tables.Count)
                    problems.Add(where + "tables lost");
                if (!besideSheet.HasInset)
                    problems.Add(where + "no numbered drawing");
                if (besideSheet.Lines.Count > 0 || besideSheet.Tables.Any(t => t.Known))
                    problems.Add(where + "lines or spots on a photo JoyPro has no spots for");
                if (besideSheet.Tables.Select(t => t.Number).Distinct().Count() != besideSheet.Tables.Count || besideSheet.Tables.Any(t => t.Number <= 0))
                    problems.Add(where + "tables not numbered one by one");
                if (besideSheet.Badges.Count != onDrawing.Tables.Count(t => t.Known))
                    problems.Add(where + "a numbered mark is missing on the drawing");
                if (besideSheet.Badges.Any(b => b.X < besideSheet.InsetX - 1 || b.X > besideSheet.InsetX + besideSheet.InsetWidth + 1 ||
                                                b.Y < besideSheet.InsetY - 1 || b.Y > besideSheet.InsetY + besideSheet.InsetHeight + 1))
                    problems.Add(where + "a mark outside the drawing");
                double photoRight = besideSheet.PictureX + besideSheet.PictureWidth;
                if (besideSheet.Tables.Any(t => t.X < photoRight))
                    problems.Add(where + "a table over the photo");
                if (besideSheet.Tables.Any(t => t.X + besideSheet.WidthOf(t) > besideSheet.Width + 1 || t.Y + besideSheet.HeightOf(t) > besideSheet.Height + 1))
                    problems.Add(where + "a table outside the sheet");
                if (Overlaps(besideSheet))
                    problems.Add(where + "tables overlap");
            }
        }
        Assert.True(models > 300, "only " + models + " models with a photo");
        Assert.True(onPhoto > 100 && beside > 100, onPhoto + " photos with spots, " + beside + " beside");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(40)));
    }

    // (2.7.7, owner) Nothing forgotten on a photo: for every device with a photo (the shipped layouts and every maker
    // photo the "Download the original picture" can fetch), every input of the device (each button, each hat direction
    // and press, each axis, switch, slider, encoder) stands in a table of the sheet shown on that photo: on its spot,
    // under "Other controls", or numbered beside the photo. The sheet does not depend on the photo's pixels, so no
    // download is needed. Report: set JOYPRO_PHOTO_INPUTS_OUT=<file>.
    [Fact]
    public void EveryPhotoSheet_ShowsEveryInputOfTheDevice()
    {
        string catalogFolder = DeviceReferenceTests.ShippedCatalog;
        DeviceCatalog catalog = DeviceCatalog.Load(catalogFolder);
        List<DeviceLayoutSet> curated = DeviceLayoutSet.LoadFolder(DevicePhotoDb.LayoutFolderOf(catalogFolder), null);
        List<string> problems = [];
        int sheets = 0, photos = 0;
        static HashSet<string> Shown(CalloutSheet sheet) =>
            sheet.Tables.SelectMany(t => t.Rows).Select(r => r.Input).Where(i => i.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (RefDevice model in catalog.Devices.Where(d => d.Origin == "catalog"))
        {
            RefDevice? baseModel = catalog.BaseOf(model);
            List<string> inputs = model.AllControls.Concat(baseModel?.AllControls ?? []).Select(c => c.Input).Where(i => i.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<DeviceLayoutSet> sets = curated.Where(s => string.Equals(s.Model, model.Id, StringComparison.OrdinalIgnoreCase) && s.PhotoKind != "lineart").ToList();
            List<DevicePhoto> usable = DevicePhotoDb.UsablePhotos(model);
            if (inputs.Count == 0 || (sets.Count == 0 && usable.Count == 0))
                continue;
            DeviceSchematic drawing = SchematicBuilder.Build(model, baseModel);
            Dictionary<string, double[]> spots = drawing.Markers.ToDictionary(m => m.Id, m => new[] { m.X, m.Y }, StringComparer.OrdinalIgnoreCase);
            CalloutSheet onDrawing = CalloutLayouter.Arrange(drawing, spots, drawing.Width, drawing.Height, null);
            void Check(string where, CalloutSheet sheet)
            {
                sheets++;
                HashSet<string> shown = Shown(sheet);
                List<string> missing = inputs.Where(i => !shown.Contains(i)).ToList();
                if (missing.Count > 0)
                    problems.Add(where + ": " + missing.Count + " of " + inputs.Count + " inputs missing: " + string.Join(", ", missing));
            }
            foreach (DeviceLayoutSet set in sets.Where(s => s.Markers.Count > 0 || s.Callouts is { Tables.Count: > 0 }))
                Check(Path.GetFileName(set.File), set.Callouts is { Tables.Count: > 0 } ? set.Callouts : CalloutLayouter.Arrange(drawing, set.Markers, 1000, 1000, null));
            foreach (DevicePhoto photo in usable)
            {
                photos++;
                bool known = sets.Any(s => s.Markers.Count > 0 && photo.Sha256.Length > 0 && string.Equals(s.PhotoSha256, photo.Sha256, StringComparison.OrdinalIgnoreCase));
                if (!known)
                    Check(model.Id + " " + photo.View + " photo (beside)", CalloutBeside.Arrange(onDrawing, 1600, 1200));
            }
        }
        string? outFile = Environment.GetEnvironmentVariable("JOYPRO_PHOTO_INPUTS_OUT");
        if (!string.IsNullOrWhiteSpace(outFile))
            File.WriteAllText(outFile, "sheets " + sheets + ", maker photos " + photos + ", sheets missing inputs " + problems.Count + Environment.NewLine + string.Join(Environment.NewLine, problems));
        Assert.True(sheets > 600, sheets + " sheets");
        Assert.True(problems.Count == 0, problems.Count + " sheets miss inputs:" + Environment.NewLine + string.Join(Environment.NewLine, problems.Take(60)));
    }

    // (2.7.7, owner: "everything must have layouts, pictures and binds") Every catalog entry can be shown: a maker photo,
    // JoyPro's own drawing of the model (DB/DeviceDrawings) or a recognizable schematic drawing - never only the class
    // outline. Left out: virtual devices, entries that name a range of self-built devices and bare controller boards for
    // self-built devices (no fixed look).
    private static readonly HashSet<string> NoFixedLook = new(StringComparer.OrdinalIgnoreCase)
    {
        "vjoy-virtual", "freejoy-controller", "openhornet-panels", "dsd-flight-series", "leobodnar-authentikit", "vkb-njoy32",
    };

    [Fact]
    public void EveryCatalogEntry_HasAPhotoOrADrawing()
    {
        string catalogFolder = DeviceReferenceTests.ShippedCatalog;
        DeviceCatalog catalog = DeviceCatalog.Load(catalogFolder);
        HashSet<string> drawn = DeviceLineArtDb.LoadFolder(DeviceLineArtDb.FolderOf(catalogFolder), null).Select(a => a.Model).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> problems = [];
        int models = 0;
        foreach (RefDevice model in catalog.Devices.Where(d => d.Origin == "catalog" && !d.Virtual && !NoFixedLook.Contains(d.Id)))
        {
            models++;
            if (DevicePhotoDb.UsablePhotos(model).Count > 0 || drawn.Contains(model.Id))
                continue;
            if (!DeviceClasses.DrawingIsRecognizable(model, SchematicBuilder.Build(model, catalog.BaseOf(model))))
                problems.Add(model.Id + " (" + model.Kind + "): no photo, no JoyPro drawing, only the class outline");
        }
        Assert.True(models > 500, models + " models");
        Assert.True(problems.Count == 0, problems.Count + " entries cannot be shown:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // (2.7.7, a coordinator's review of the renders) Every shipped sheet: key names in full (no "BOAT SWITC"), no grouped
    // table with a block of empty cells, no tables over each other or over the photo, every line starting on the photo
    // at a table that exists, every table with a spot having its line, grouped keys that stand apart dotted.
    [Fact]
    public void EveryShippedSheet_FullNames_NoGaps_NoOverlaps_LinesOnThePhoto()
    {
        string catalogFolder = DeviceReferenceTests.ShippedCatalog;
        DeviceCatalog catalog = DeviceCatalog.Load(catalogFolder);
        List<string> problems = [];
        int sheets = 0;
        foreach (DeviceLayoutSet set in DeviceLayoutSet.LoadFolder(DevicePhotoDb.LayoutFolderOf(catalogFolder), null).Where(s => s.Callouts is { Tables.Count: > 0 }))
        {
            RefDevice? model = catalog.Find(set.Model);
            if (model == null)
                continue;
            sheets++;
            CalloutSheet sheet = set.Callouts!;
            string where = Path.GetFileName(set.File) + ": ";
            DeviceSchematic schematic = SchematicBuilder.Build(model, catalog.BaseOf(model));
            Dictionary<string, SchematicMarker> parts = schematic.Markers.ToDictionary(m => m.Id, m => m, StringComparer.OrdinalIgnoreCase);
            foreach (CalloutTable t in sheet.Tables.Where(t => t.Grid))
            {
                foreach (CalloutRow r in t.Rows.Where(r => r.Part.Length > 0 && parts.ContainsKey(r.Part)))
                {
                    SchematicMarker m = parts[r.Part];
                    string name = (m.Short ?? string.Empty).Trim().Length > 0 ? m.Short.Trim() : CalloutLayouter.PartTitle(m);
                    // A compact list of spare / attached-panel / unconfirmed inputs carries the shared words in its title, so a line
                    // keeps only its own part of the name (the input number, or the switch name without the panel prefix).
                    bool compactList = t.Id.StartsWith("list:", StringComparison.OrdinalIgnoreCase);
                    if (compactList ? r.Label.Trim().Length == 0 || name.IndexOf(r.Label.Trim(), StringComparison.OrdinalIgnoreCase) < 0
                                    : name.Length > 0 && !r.Label.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                        problems.Add(where + "cut key name '" + r.Label + "' (" + name + ")");
                }
                int cells = sheet.BodyRows(t) * Math.Max(1, t.Columns), used = t.VisibleRows().Count;
                if (cells - used > Math.Max(2, cells * 0.25))
                    problems.Add(where + "grouped table with empty cells: " + t.Title + " (" + used + " of " + cells + ")");
            }
            CalloutCheck check = CalloutLayouter.Check(sheet);
            if (check.Overlaps > 0)
                problems.Add(where + check);
            foreach (CalloutLine line in sheet.Lines)
            {
                if (sheet.Table(line.Table) == null)
                    problems.Add(where + "a line without its table: " + line.Table);
                double[] p = line.Points[0];
                if (p[0] < sheet.PictureX - 1 || p[0] > sheet.PictureX + sheet.PictureWidth + 1 || p[1] < sheet.PictureY - 1 || p[1] > sheet.PictureY + sheet.PictureHeight + 1)
                    problems.Add(where + "a line starting outside the photo: " + line.Table);
            }
            foreach (CalloutTable t in sheet.Tables.Where(t => t.Known && !t.NoLine && sheet.LineOf(t.Id) == null))
                problems.Add(where + "a table with a spot but no line: " + t.Title);
        }
        Assert.True(sheets > 250, sheets + " sheets");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(60)));
    }

    // (2.7.7) A product photo on a white backdrop on the dark page: the backdrop goes, the product (with its own light
    // parts inside its outline) stays.
    [Fact]
    public void WhiteBackdrop_IsKeyedOut_ProductKept()
    {
        const int w = 120, h = 100, stride = w * 4;
        byte[] px = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = y * stride + x * 4;
                double dx = x - 60, dy = y - 50;
                bool body = dx * dx + dy * dy < 30 * 30;
                bool lightPart = dx * dx + dy * dy < 8 * 8;
                byte v = (byte)(lightPart ? 250 : body ? 30 : 255);
                px[o] = px[o + 1] = px[o + 2] = v;
                px[o + 3] = 255;
            }
        }
        Assert.True(PhotoBackdrop.LightBorderShare(px, w, h, stride) > 0.9);
        Assert.True(PhotoBackdrop.KeyOut(px, w, h, stride));
        Assert.Equal(0, px[3]);                                  // corner: backdrop gone
        Assert.Equal(255, px[50 * stride + 60 * 4 + 3]);         // the light part inside the product stays
        Assert.Equal(255, px[50 * stride + 40 * 4 + 3]);         // the product's body stays
        Assert.True(PhotoBackdrop.LightBorderShare(px, w, h, stride) < 0.05);
        // A photo on a dark or busy backdrop is left alone.
        byte[] dark = Enumerable.Repeat((byte)20, stride * h).ToArray();
        for (int i = 3; i < dark.Length; i += 4)
            dark[i] = 255;
        Assert.False(PhotoBackdrop.KeyOut(dark, w, h, stride));
    }

    // (2.7.7) Studio photos with a graded backdrop (a light grey floor fading to white, as on the CH product shots) and
    // letterboxed photos (a grey photo band between white bars) are keyed too; a light grey product part stays.
    [Fact]
    public void GradedBackdrop_IsKeyedOut_LightProductPartKept()
    {
        const int w = 200, h = 160, stride = w * 4;
        byte[] px = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = y * stride + x * 4;
                double dx = x - 100, dy = y - 80;
                bool body = dx * dx + dy * dy < 40 * 40;
                bool plate = Math.Abs(dx) < 15 && Math.Abs(dy) < 10;   // a light grey part inside the dark body
                byte back = (byte)(250 - y * 45 / h);                    // 250 at the top to 205 at the bottom
                byte v = plate ? (byte)200 : body ? (byte)35 : back;
                px[o] = px[o + 1] = px[o + 2] = v;
                px[o + 3] = 255;
            }
        }
        Assert.True(PhotoBackdrop.KeyOut(px, w, h, stride));
        Assert.Equal(0, px[3]);                                       // top left
        Assert.Equal(0, px[(h - 1) * stride + (w - 1) * 4 + 3]);      // bottom right (the darker end of the grade)
        Assert.Equal(255, px[80 * stride + 100 * 4 + 3]);             // the light grey plate stays
        Assert.Equal(255, px[80 * stride + 70 * 4 + 3]);              // the body stays
        Assert.True(PhotoBackdrop.LightBorderShare(px, w, h, stride) < 0.05);
    }

    // (2.7.7, PFC Cirrus pedals) A white backdrop inside a transparent margin is keyed too (it sat as a white rectangle
    // on the dark page): the border is the edge of the opaque part.
    [Fact]
    public void WhiteBackdrop_InATransparentMargin_IsKeyedOut()
    {
        const int w = 140, h = 120, stride = w * 4;
        byte[] px = new byte[stride * h];
        for (int y = 10; y < h - 10; y++)
        {
            for (int x = 10; x < w - 10; x++)
            {
                int o = y * stride + x * 4;
                double dx = x - 70, dy = y - 60;
                byte v = (byte)(dx * dx + dy * dy < 30 * 30 ? 30 : 255);
                px[o] = px[o + 1] = px[o + 2] = v;
                px[o + 3] = 255;
            }
        }
        Assert.True(PhotoBackdrop.LightBorderShare(px, w, h, stride) > 0.9);
        Assert.True(PhotoBackdrop.KeyOut(px, w, h, stride));
        Assert.Equal(0, px[12 * stride + 12 * 4 + 3]);           // the white backdrop inside the margin is gone
        Assert.Equal(255, px[60 * stride + 70 * 4 + 3]);         // the product stays
    }


    // (2.7.7) Keys that are no keypad (a column of option buttons and the row under the display, as on the CarrierAce
    // UFC) become one grouped list: one key per line, full names, keys of one name numbered, a dot on each key.
    [Fact]
    public void KeysInAnLShape_BecomeAGroupedList_WithFullNumberedNames()
    {
        DeviceSchematic schematic = new() { Width = 1000, Height = 1000 };
        Dictionary<string, double[]> spots = new(StringComparer.OrdinalIgnoreCase);
        int n = 0;
        void Key(string name, double x, double y)
        {
            string id = "panel.button." + ++n;
            schematic.Markers.Add(new SchematicMarker { Id = id, Type = "button", Name = name, Short = name, Inputs = [new SchematicInput { Input = "JOY_BTN" + n, Control = id }] });
            spots[id] = [x, y];
        }
        for (int i = 0; i < 4; i++)
            Key("OPTION SELECT", 0.60, 0.30 + i * 0.05);
        foreach ((string name, int i) in new[] { "ILS", "D/L", "BCN", "ON/OFF" }.Select((s, i) => (s, i)))
            Key(name, 0.60 + i * 0.05, 0.50);
        Key("BOAT SWITCH LONG NAME", 0.30, 0.80);
        CalloutTable grid = Assert.Single(CalloutLayouter.BuildTables(schematic, spots, 1000, 1000, null), t => t.Grid);
        Assert.Equal(1, grid.Columns);
        Assert.Equal(8, grid.Members.Count);
        Assert.Equal(["OPTION SELECT 1", "OPTION SELECT 2", "OPTION SELECT 3", "OPTION SELECT 4", "ILS", "D/L", "BCN", "ON/OFF"], grid.Rows.Select(r => r.Label));
        // The line goes to a key, not to the empty middle of the L.
        Assert.Contains(grid.Members, m => Math.Abs(m[0] - grid.SpotX) < 1e-6 && Math.Abs(m[1] - grid.SpotY) < 1e-6);
        CalloutSheet sheet = CalloutLayouter.Arrange(schematic, spots, 1000, 1000, null);
        CalloutTable arranged = sheet.Tables.Single(t => t.Grid);
        Assert.Equal(8, sheet.BodyRows(arranged));
        CalloutSheet again = CalloutSheet.Parse(sheet.ToJson());
        Assert.Equal(8, again.Tables.Single(t => t.Grid).Members.Count);
    }

    private static bool Overlaps(CalloutSheet sheet)
    {
        List<double[]> rects = sheet.Tables.Select(sheet.RectOf).ToList();
        for (int i = 0; i < rects.Count; i++)
        {
            for (int j = i + 1; j < rects.Count; j++)
            {
                double[] a = rects[i], b = rects[j];
                if (a[0] < b[0] + b[2] - 0.5 && b[0] < a[0] + a[2] - 0.5 && a[1] < b[1] + b[3] - 0.5 && b[1] < a[1] + a[3] - 0.5)
                    return true;
            }
        }
        return false;
    }

    // The Layout page's canvas with a photo and the tables beside it, light and dark (opt-in, needs photo files):
    //   set JOYPRO_PHOTO_TABLES_OUT=<folder> & set JOYPRO_PHOTO_TABLES_PHOTOS=<folder with <catalog id>.<png|jpg> files>
    //   dotnet test gui/JoyPro.Gui.Tests --filter PhotoTablesTests
    // Files: photo-tables-<id>-<theme>.png.
    [Fact]
    public void RenderTheLayoutCanvas_WithPhotosBesideTheirTables()
    {
        string? outDir = Environment.GetEnvironmentVariable("JOYPRO_PHOTO_TABLES_OUT");
        string? photos = Environment.GetEnvironmentVariable("JOYPRO_PHOTO_TABLES_PHOTOS");
        if (string.IsNullOrWhiteSpace(outDir) || string.IsNullOrWhiteSpace(photos) || !Directory.Exists(photos))
            return;
        Directory.CreateDirectory(outDir);
        DeviceCatalog catalog = DeviceCatalog.Load(DeviceReferenceTests.ShippedCatalog);
        AvaloniaRenderThread.Run(() =>
        {
            foreach (string file in Directory.GetFiles(photos).Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)))
            {
                RefDevice? model = catalog.Find(Path.GetFileNameWithoutExtension(file));
                if (model == null)
                    continue;
                using Bitmap photo = new(file);
                DeviceSchematic drawing = SchematicBuilder.Build(model, catalog.BaseOf(model));
                Dictionary<string, double[]> spots = drawing.Markers.ToDictionary(m => m.Id, m => new[] { m.X, m.Y }, StringComparer.OrdinalIgnoreCase);
                CalloutSheet sheet = CalloutBeside.Arrange(CalloutLayouter.Arrange(drawing, spots, drawing.Width, drawing.Height, null), photo.Size.Width, photo.Size.Height);
                CalloutSheetViewModel callouts = new();
                callouts.ShowFixed(sheet);
                foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
                {
                    Application.Current!.RequestedThemeVariant = variant;
                    CalloutSheetCanvas canvas = new() { Callouts = callouts, Source = photo, InsetSchematic = drawing, Width = 1600, Height = 1000 };
                    Size size = new(1600, 1000);
                    canvas.Measure(size);
                    canvas.Arrange(new Rect(size));
                    AvaloniaRenderThread.Pump();
                    canvas.Fit();
                    using RenderTargetBitmap bitmap = new(new PixelSize(1600, 1000));
                    bitmap.Render(canvas);
                    string target = Path.Combine(outDir, "photo-tables-" + model.Id + "-" + theme + ".png");
                    bitmap.Save(target);
                    Assert.True(new FileInfo(target).Length > 5000);
                }
            }
        });
    }
}
