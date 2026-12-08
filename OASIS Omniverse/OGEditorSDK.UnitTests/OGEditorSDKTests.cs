using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OGEditorSDK.MapFormat;

namespace OGEditorSDK.UnitTests;

[TestClass]
public class OGEditorSDKTests
{
    [TestMethod]
    public void Sidecar_round_trips_on_a_comma_decimal_machine_with_awkward_names()
    {
        var directory = Directory.CreateTempSubdirectory("ogeditor-ut-");
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var map = Path.Combine(directory.FullName, "e1m1.map");
            const string name = "The \"Boss\" {elite}\\guard\nline two";
            OGMapSidecar.AppendPortal(map, new PortalEntry { ThingId = 1, X = 1.5, Y = -2.25, DestinationGame = OGameId.ODOOM, DestinationMap = "MAP01", DestinationZ = 64.5 });
            OGMapSidecar.AppendCrossGameEntity(map, new CrossGameEntityEntry { ThingId = 2, ThingType = 5302, SourceGame = OGameId.OQUAKE, DisplayName = name });

            var loaded = OGMapSidecar.Load(map);

            Assert.AreEqual(1, loaded.Portals.Count);
            Assert.AreEqual(1.5, loaded.Portals[0].X);
            Assert.AreEqual(-2.25, loaded.Portals[0].Y);
            Assert.AreEqual(64.5, loaded.Portals[0].DestinationZ);
            Assert.AreEqual(1, loaded.CrossGameEntities.Count);
            Assert.AreEqual(name, loaded.CrossGameEntities[0].DisplayName);
            Assert.IsTrue(File.ReadAllText(OGMapSidecar.GetSidecarPath(map)).Contains("\"x\": 1.500"));
        }
        finally { CultureInfo.CurrentCulture = culture; directory.Delete(true); }
    }

    [TestMethod]
    public void Catalog_aliases_share_the_base_game_assets()
    {
        CollectionAssert.AreEqual(OGAssetCatalog.ForGame(OGameId.OQUAKE2).ToList(), OGAssetCatalog.ForGame("oquake2-rtx").ToList());
        var first = OGAssetCatalog.All[0];
        Assert.AreEqual(first.ThingType, OGAssetCatalog.ByThingType(first.ThingType).ThingType);
        Assert.IsNull(OGAssetCatalog.ByThingType(-1));
        Assert.IsTrue(OGAssetCatalog.IsOasisType(3010));
        Assert.IsFalse(OGAssetCatalog.IsOasisType(1));
    }

    [TestMethod]
    public void Unmapped_entity_keeps_its_original_classname()
    {
        var map = new OGMapIR();
        map.PointEntities.Add(new OGPointEntity { Classname = "mod_custom_thing" });
        var diagnostics = new List<OGConversionDiagnostic>();

        OGEntityRemapper.Remap(map, "quake", "quake2", diagnostics);

        Assert.AreEqual("info_oasis_unknown", map.PointEntities[0].Classname);
        Assert.AreEqual("mod_custom_thing", map.PointEntities[0].Keys["oasis_original_classname"]);
        Assert.AreEqual(1, diagnostics.Count);
    }

    [TestMethod]
    public void Unknown_format_is_reported_and_nothing_is_written()
    {
        var result = new OGMapConverter().Convert("missing.map", "nope", "out.map", "quake");
        Assert.IsFalse(result.Success);
        Assert.AreEqual(1, result.Diagnostics.Count);
    }
}
