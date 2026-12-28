using System;
using System.IO;
using System.Linq;
using OGEditorSDK.MapFormat;
using Xunit;

namespace OGEditorSDK.IntegrationTests
{
    /// <summary>Real files on disk, written and read back by the shipping adapters.</summary>
    public sealed class MapFileRoundTripTests : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("ogeditor-maps-").FullName;
        private string At(string name) => Path.Combine(_directory, name);
        public void Dispose() => Directory.Delete(_directory, true);

        [Theory]
        [InlineData("doom", "map.wad")]
        [InlineData("udmf", "map.udmf")]
        public void SectorMapsRoundTrip(string format, string file)
        {
            var adapter = OGMapFormatRegistry.Instance.Get(format);
            adapter.Write(SampleMaps.Sector(), At(file));

            Assert.True(adapter.CanRead(At(file)));
            var map = adapter.Read(At(file));

            var sector = Assert.IsType<OGSector>(Assert.Single(map.WorldGeometry));
            Assert.Equal(128, sector.CeilingHeight);
            Assert.Equal(4, sector.Linedefs.Count);
            Assert.All(sector.Linedefs, l => Assert.Equal("STARTAN3", l.MiddleTexture));
            var thing = Assert.Single(map.PointEntities);
            Assert.EndsWith("3001", thing.Classname);
            Assert.Equal(64, thing.Origin.X);
            Assert.Equal(32, thing.Origin.Y);
        }

        [Fact]
        public void DukeMapsKeepThePlayerStartAndSprites()
        {
            var adapter = OGMapFormatRegistry.Instance.Get("duke3d");
            var source = new OGMapIR();
            source.PointEntities.Add(new OGPointEntity { Classname = "info_player_start", Origin = new OGVector3(96, 64, 8), Angle = 90 });
            source.PointEntities.Add(new OGPointEntity { Classname = "build_sprite_1680", Origin = new OGVector3(32, 16, 0) });
            adapter.Write(source, At("start.map"));

            var map = adapter.Read(At("start.map"));

            var start = map.PointEntities.Single(e => e.Classname == "info_player_start");
            Assert.Equal(96, start.Origin.X);
            Assert.Equal(64, start.Origin.Y);
            Assert.Equal(8, start.Origin.Z);
            Assert.Equal(90, start.Angle);
            Assert.Contains(map.PointEntities, e => e.Classname == "build_sprite_1680");
        }

        [Fact]
        public void UdmfKeepsThingAndLineActionsAndDoomWarnsThatItCannot()
        {
            var source = SampleMaps.Sector();
            source.PointEntities[0].Keys["tid"] = "12";
            source.PointEntities[0].Keys["arg0"] = "3";
            ((OGSector)source.WorldGeometry[0]).Linedefs[0].Args[1] = 7;
            var udmf = OGMapFormatRegistry.Instance.Get("udmf");
            udmf.Write(source, At("actions.udmf"));

            var map = udmf.Read(At("actions.udmf"));

            var thing = Assert.Single(map.PointEntities);
            Assert.Equal("12", thing.GetKey("tid"));
            Assert.Equal("3", thing.GetKey("arg0"));
            Assert.Contains(((OGSector)map.WorldGeometry[0]).Linedefs, l => l.Args[1] == 7);

            var result = new OGMapConverter().Convert(At("actions.udmf"), "udmf", At("actions.wad"), "doom");
            Assert.Contains(result.Diagnostics, d => d.Message.Contains("tid/special/args"));
        }

        [Fact]
        public void QuakeMapsRoundTrip()
        {
            var adapter = OGMapFormatRegistry.Instance.Get("quake");
            adapter.Write(SampleMaps.Brush(), At("start.map"));

            var map = adapter.Read(At("start.map"));

            var brush = Assert.IsType<OGBrush>(Assert.Single(map.WorldGeometry));
            Assert.Equal(2, brush.Faces.Count);
            Assert.All(brush.Faces, f => Assert.Equal("city4_6", f.Texture));
            var player = Assert.Single(map.PointEntities);
            Assert.Equal("info_player_start", player.Classname);
            Assert.Equal(24, player.Origin.Z);
        }

        [Fact]
        public void TruncatedQuakeFaceIsAReadError()
        {
            File.WriteAllText(At("bad.map"), "{\n\"classname\" \"worldspawn\"\n{\n( 0 0 0 ) ( 1 0 0 ) tex\n}\n}\n");

            var result = new OGMapConverter().Convert(At("bad.map"), "quake", At("out.map"), "quake");

            Assert.False(result.Success);
            Assert.Contains("Failed to read map", result.Diagnostics.Single().Message);
            Assert.False(File.Exists(At("out.map")));
        }

        [Fact]
        public void DoomToUdmfKeepsTheThings()
        {
            OGMapFormatRegistry.Instance.Get("doom").Write(SampleMaps.Sector(), At("in.wad"));

            var result = new OGMapConverter().Convert(At("in.wad"), "doom", At("out.udmf"), "udmf");

            Assert.True(result.Success, string.Join("; ", result.Diagnostics));
            var thing = Assert.Single(OGMapFormatRegistry.Instance.Get("udmf").Read(At("out.udmf")).PointEntities);
            Assert.Equal("3001", thing.GetKey("type"));
        }

        [Fact]
        public void DoomToQuakeKeepsEntityPositions()
        {
            OGMapFormatRegistry.Instance.Get("doom").Write(SampleMaps.Sector(), At("in.wad"));

            var result = new OGMapConverter().Convert(At("in.wad"), "doom", At("out.map"), "quake");

            Assert.True(result.Success, string.Join("; ", result.Diagnostics));
            var entity = Assert.Single(OGMapFormatRegistry.Instance.Get("quake").Read(At("out.map")).PointEntities);
            Assert.Equal(64, entity.Origin.X);
            Assert.Equal(32, entity.Origin.Y);
        }
    }
}
