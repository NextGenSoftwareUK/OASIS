using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OGEditorSDK;
using OGEditorSDK.MapFormat;
using Xunit;

namespace OGEditorSDK.UnitTests
{
    public sealed class AssetCatalogTests
    {
        [Fact]
        public void PortalIsUniversalAndPresentForEveryGame()
        {
            Assert.Equal("oasis_portal", OGAssetCatalog.ByThingType(OGameId.PORTAL_THING_TYPE).NativeClassname);
            foreach (string game in OGameId.All)
                Assert.Contains(OGAssetCatalog.ForGame(game), a => a.ThingType == OGameId.PORTAL_THING_TYPE);
        }

        [Theory]
        [InlineData(OGameId.OQUAKE2_RTX, OGameId.OQUAKE2)]
        [InlineData(OGameId.ODUKE3D_RT, OGameId.ODUKE3D)]
        [InlineData(OGameId.ODOOM3_BFG, OGameId.ODOOM3)]
        public void VariantGamesShareTheirBaseGamesAssets(string variant, string baseGame)
        {
            Assert.Equal(OGAssetCatalog.ForGame(baseGame).Select(a => a.ThingType),
                OGAssetCatalog.ForGame(variant.ToLowerInvariant()).Select(a => a.ThingType));
        }

        [Fact]
        public void UnknownThingTypeIsNotFound() => Assert.Null(OGAssetCatalog.ByThingType(-12345));
    }

    public sealed class EntityMappingTests
    {
        [Fact]
        public void ClassnameLookupIsCaseInsensitiveAndUnknownIsMinusOne()
        {
            Assert.Equal(5303, OGEntityMappings.ClassnameToDstThingType("MONSTER_SHAMBLER", "quake"));
            Assert.Equal(5900, OGEntityMappings.ClassnameToDstThingType("oasis_portal_exit", "doom"));
            Assert.Equal(-1, OGEntityMappings.ClassnameToDstThingType("not_an_entity", "quake"));
            Assert.Equal(-1, OGEntityMappings.ClassnameToDstThingType(null, "quake"));
            Assert.Equal("monster_shambler", OGEntityMappings.ThingTypeToDstClassname(5303, "quake"));
        }

        [Fact]
        public void RemapperKeepsUnmappedEntitiesAndRecordsTheirOriginalClassname()
        {
            var map = new OGMapIR();
            map.PointEntities.Add(new OGPointEntity { Classname = "custom_thing" });
            var diagnostics = new System.Collections.Generic.List<OGConversionDiagnostic>();

            OGEntityRemapper.Remap(map, "quake", "quake2", diagnostics);

            var entity = Assert.Single(map.PointEntities);
            Assert.Equal("info_oasis_unknown", entity.Classname);
            Assert.Equal("custom_thing", entity.GetKey("oasis_original_classname"));
            Assert.Equal("quake", entity.GetKey("oasis_original_format"));
            Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(diagnostics).Severity);
        }
    }

    public sealed class SidecarTests : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("ogeditor-sidecar-").FullName;
        private string Map => Path.Combine(_directory, "e1m1.map");
        public void Dispose() => Directory.Delete(_directory, true);

        private static PortalEntry Portal() => new PortalEntry
        {
            ThingId = 7, X = 1.5, Y = -2.25, DestinationGame = "OQUAKE", DestinationMap = "e2m1",
            DestinationX = 10.5, DestinationY = 20, DestinationZ = -30
        };

        private void AssertRoundTrips()
        {
            OGMapSidecar.AppendPortal(Map, Portal());
            OGMapSidecar.AppendCrossGameEntity(Map, new CrossGameEntityEntry
            { ThingId = 8, ThingType = 5303, SourceGame = "OQUAKE", DisplayName = "Shambler" });

            var data = OGMapSidecar.Load(Map);

            var portal = Assert.Single(data.Portals);
            Assert.Equal(1.5, portal.X);
            Assert.Equal(-2.25, portal.Y);
            Assert.Equal(10.5, portal.DestinationX);
            Assert.Equal("e2m1", portal.DestinationMap);
            Assert.Equal(5303, Assert.Single(data.CrossGameEntities).ThingType);
        }

        [Fact]
        public void AppendingTheSamePortalTwiceKeepsOneCopy()
        {
            OGMapSidecar.AppendPortal(Map, Portal());
            OGMapSidecar.AppendPortal(Map, Portal());
            Assert.Single(OGMapSidecar.Load(Map).Portals);
        }

        [Fact]
        public void PathSitsBesideTheMap() =>
            Assert.Equal(Path.Combine(_directory, "oasis_e1m1.json"), OGMapSidecar.GetSidecarPath(Map));

        [Fact]
        public void MissingSidecarIsEmpty() => Assert.Empty(OGMapSidecar.Load(Map).Portals);

        [Fact]
        public void PortalsAndEntitiesRoundTrip()
        {
            var previous = CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; AssertRoundTrips(); }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [Fact]
        public void PortalsRoundTripOnAMachineThatUsesDecimalCommas()
        {
            var previous = CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture = new CultureInfo("de-DE"); AssertRoundTrips(); }
            finally { CultureInfo.CurrentCulture = previous; }
        }
    }

    public sealed class ConverterTests
    {
        [Fact]
        public void AnAdapterLibraryThatCannotBeLoadedIsReported()
        {
            string directory = Directory.CreateTempSubdirectory("ogeditor-adapters-").FullName;
            try
            {
                File.WriteAllText(Path.Combine(directory, "broken.dll"), "not an assembly");
                var registry = new OGMapFormatRegistry();
                registry.LoadAdapters(directory);
                Assert.Contains("broken.dll", Assert.Single(registry.Diagnostics).Message);
            }
            finally { Directory.Delete(directory, true); }
        }

        [Theory]
        [InlineData("duke3d")]
        [InlineData("wolf3d")]
        public void AnEntityWithNoSpriteNumberIsWarnedAbout(string format)
        {
            var map = new OGMapIR();
            map.PointEntities.Add(new OGPointEntity { Classname = "monster_shambler" });
            var warnings = OGMapFormatRegistry.Instance.Get(format).ValidateForWrite(map);
            Assert.Contains(warnings, d => d.EntityClass == "monster_shambler");
        }

        [Theory]
        [InlineData("nope", "quake", "source")]
        [InlineData("quake", "nope", "destination")]
        public void UnknownFormatIsReportedAsAnError(string source, string destination, string which)
        {
            var result = new OGMapConverter().Convert("a", source, "b", destination);
            Assert.False(result.Success);
            Assert.Contains(which, Assert.Single(result.Diagnostics).Message);
        }

        [Fact]
        public void FidelityIsLosslessWithinAFamilyAndZeroForUnknownFormats()
        {
            var converter = new OGMapConverter();
            Assert.Equal(1f, converter.GetFidelity("doom", "udmf"));
            Assert.True(converter.GetFidelity("wolf3d", "quake") < 1f);
            Assert.Equal(0f, converter.GetFidelity("nope", "quake"));
        }

        [Fact]
        public void RegistryRejectsNullAndUnknownFormats()
        {
            var registry = new OGMapFormatRegistry();
            Assert.Throws<ArgumentNullException>(() => registry.Register(null));
            Assert.Throws<InvalidOperationException>(() => registry.Get("quake"));
            Assert.Null(registry.DetectFromFile("missing.map"));
        }

        [Fact]
        public void PlaneNormalComesFromTheThreePoints()
        {
            var plane = OGPlane.FromPoints(new OGVector3(0, 0, 8), new OGVector3(1, 0, 8), new OGVector3(0, 1, 8));
            Assert.Equal(1f, plane.Normal.Z, 5);
            Assert.Equal(8f, plane.Distance, 5);
        }
    }
}
