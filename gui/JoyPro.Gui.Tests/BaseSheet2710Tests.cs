using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using JoyPro.DeviceReference;
using Xunit;

namespace JoyPro.Gui.Tests;

// 2.7.10: a grip on a base with its own switches and knobs (WinWing F-15EX handles on the Orion 2 base) gets a second
// sheet for the base, on the base's curated picture, and the base buttons leave the grip's sheet. Hats carry their real
// names (TMS/DMS/CMS/trim) in the table titles and a short tag at their spot. Static: shipped catalog only.
[SupportedOSPlatform("windows")]
public sealed class BaseSheet2710Tests
{
    private const string Pair = "winwing-strikeace-ex-throttle-grip-pair";
    private const string OrionBase = "winwing-orion2-throttle-base";
    private const string ViperEx = "winwing-viperace-ex-joystick-grip";

    private static readonly DeviceCatalog Catalog = DeviceCatalog.Load(DeviceReferenceTests.ShippedCatalog);

    [Fact]
    public void GripOnOrionBase_HasABaseSheetWithTheBaseCuratedSpots()
    {
        RefDevice pair = Catalog.Find(Pair)!;
        RefDevice? baseModel = Catalog.SheetBaseOf(pair);
        Assert.NotNull(baseModel);
        Assert.Equal(OrionBase, baseModel!.Id);

        // The grip's sheet lists no base button and no base knob.
        HashSet<string> onBase = DeviceCatalog.BaseSheetInputs(baseModel);
        Assert.NotEmpty(onBase);
        DeviceSchematic grip = SchematicBuilder.ForSheet(pair, Catalog);
        List<string> leaked = grip.Markers.SelectMany(m => m.Inputs).Select(i => i.Input).Where(onBase.Contains).ToList();
        Assert.Empty(leaked);
        Assert.Contains(grip.Markers, m => m.HasInputs);

        // The base has its own curated picture, and its sheet puts the base's controls on those spots.
        List<DeviceLayoutSet> sets = DeviceLayoutSet.LoadFolder(DevicePhotoDb.LayoutFolderOf(DeviceReferenceTests.ShippedCatalog), []);
        DeviceLayoutSet? curated = sets.FirstOrDefault(s => s.Model == OrionBase && s.Markers.Count >= 20);
        Assert.NotNull(curated);
        DeviceSchematic baseSheet = SchematicBuilder.ForSheet(baseModel, Catalog);
        int placed = baseSheet.Markers.Count(m => m.HasInputs && curated!.Markers.ContainsKey(m.Id));
        Assert.True(placed >= 15, "base controls on curated spots: " + placed);

        // A saved grip sheet that still has a base-only table loses it.
        CalloutSheet sheet = new();
        string baseInput = onBase.First();
        sheet.Tables.Add(new CalloutTable { Id = "t-base", Title = "Base", Rows = { new CalloutRow { Input = baseInput } } });
        Assert.True(CalloutLayouter.DropBaseTables(sheet, pair, Catalog));
        Assert.Empty(sheet.Tables);

        // The left handle's back hat has its own inputs (no clash with the right handle's hats).
        Assert.Contains(pair.Controls, c => c.Control == "throttle.hat.5.up");
    }

    [Fact]
    public void HatTitles_UseTheRealNames()
    {
        RefDevice viper = Catalog.Find(ViperEx)!;
        Assert.Null(Catalog.SheetBaseOf(viper));
        DeviceSchematic schematic = SchematicBuilder.ForSheet(viper, Catalog);
        List<string> titles = schematic.Markers.Select(CalloutLayouter.PartTitle).ToList();
        Assert.Contains("TMS hat", titles);
        Assert.Contains("DMS hat", titles);
        Assert.Contains("CMS hat", titles);

        // A shipped/saved sheet with the generic name gets the real one; a typed title stays.
        SchematicMarker tms = schematic.Markers.First(m => CalloutLayouter.PartTitle(m) == "TMS hat");
        CalloutSheet sheet = new();
        sheet.Tables.Add(new CalloutTable { Id = "a", Title = DeviceVocabulary.ElementName(tms.Id), Parts = { tms.Id } });
        sheet.Tables.Add(new CalloutTable { Id = "b", Title = "My hat", Parts = { tms.Id } });
        Assert.True(CalloutLayouter.NameGenericTitles(sheet, schematic));
        Assert.Equal("TMS hat", sheet.Tables[0].Title);
        Assert.Equal("My hat", sheet.Tables[1].Title);

        // The short tag at the spot.
        Assert.Equal("TMS", CalloutLayouter.SpotTag(sheet.Tables[0]));
        Assert.Equal("H5", CalloutLayouter.SpotTag(new CalloutTable { Title = "Hat 5", Parts = { "joystick.hat.5" } }));
        Assert.Equal(string.Empty, CalloutLayouter.SpotTag(new CalloutTable { Title = "Trigger", Parts = { "joystick.trigger" } }));
    }
}
