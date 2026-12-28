using OGEditorSDK.MapFormat;

namespace OGEditorSDK.IntegrationTests
{
    /// <summary>Small real maps, built in memory and written through the shipping adapters.</summary>
    internal static class SampleMaps
    {
        /// <summary>One square sector with four one-sided walls and one Imp (Doom thing 3001).</summary>
        internal static OGMapIR Sector()
        {
            var corners = new[]
            {
                new OGVertex2D { X = 0, Y = 0 }, new OGVertex2D { X = 0, Y = 128 },
                new OGVertex2D { X = 128, Y = 128 }, new OGVertex2D { X = 128, Y = 0 }
            };
            var sector = new OGSector { FloorHeight = 0, CeilingHeight = 128, FloorTexture = "FLOOR4_8", CeilingTexture = "CEIL3_5" };
            for (int i = 0; i < 4; i++)
                sector.Linedefs.Add(new OGLinedef { Start = corners[i], End = corners[(i + 1) % 4], MiddleTexture = "STARTAN3" });

            var map = new OGMapIR { MapName = "MAP01" };
            map.WorldGeometry.Add(sector);
            var imp = new OGPointEntity { Classname = "doom_thing_3001", Origin = new OGVector3(64, 32, 0), Angle = 90 };
            imp.Keys["type"] = "3001";
            imp.Keys["options"] = "7";
            map.PointEntities.Add(imp);
            return map;
        }

        /// <summary>One brush face set and one player start, in Quake form (origin held as a key, as a read map has it).</summary>
        internal static OGMapIR Brush()
        {
            var brush = new OGBrush();
            brush.Faces.Add(Face(new OGVector3(0, 0, 0), new OGVector3(0, 64, 0), new OGVector3(64, 0, 0)));
            brush.Faces.Add(Face(new OGVector3(0, 0, 64), new OGVector3(64, 0, 64), new OGVector3(0, 64, 64)));
            var map = new OGMapIR { MapName = "start" };
            map.WorldGeometry.Add(brush);
            var player = new OGPointEntity { Classname = "info_player_start", Origin = new OGVector3(32, 32, 24) };
            player.Keys["origin"] = "32 32 24";
            map.PointEntities.Add(player);
            return map;
        }

        private static OGBrushFace Face(OGVector3 a, OGVector3 b, OGVector3 c) => new OGBrushFace
        {
            P1 = a, P2 = b, P3 = c, Plane = OGPlane.FromPoints(a, b, c), Texture = "city4_6", Scale = new OGVector2(1, 1)
        };
    }
}
