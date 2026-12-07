using OGEditorSDK.MapFormat;

namespace OGEditorSDK.TestHarness;

/// <summary>Converts a real Quake .map file on disk to Quake 3 and reads the written file back.</summary>
public static class MapRoundTrip
{
    private const string Map = """
        {
        "classname" "worldspawn"
        "message" "round trip"
        {
        ( -64 -64 -16 ) ( -64 -63 -16 ) ( -64 -64 -15 ) wall 0 0 0 1 1
        ( -64 -64 -16 ) ( -64 -64 -15 ) ( -63 -64 -16 ) wall 0 0 0 1 1
        ( -64 -64 -16 ) ( -63 -64 -16 ) ( -64 -63 -16 ) wall 0 0 0 1 1
        ( 64 64 16 ) ( 64 65 16 ) ( 65 64 16 ) wall 0 0 0 1 1
        ( 64 64 16 ) ( 65 64 16 ) ( 64 64 17 ) wall 0 0 0 1 1
        ( 64 64 16 ) ( 64 64 17 ) ( 64 65 16 ) wall 0 0 0 1 1
        }
        }
        {
        "classname" "monster_dog"
        "origin" "16 32 24"
        }
        """;

    public static string Run()
    {
        var directory = Directory.CreateTempSubdirectory("ogeditor-it-");
        try
        {
            var source = Path.Combine(directory.FullName, "source.map");
            var target = Path.Combine(directory.FullName, "target.map");
            File.WriteAllText(source, Map);

            var result = new OGMapConverter().Convert(source, "quake", target, "quake3");
            Require(result.Success, "Conversion failed: " + string.Join("; ", result.Diagnostics));

            var written = OGMapFormatRegistry.Instance.Get("quake3").Read(target);
            Require(written.WorldGeometry.Count == 1, $"Expected 1 world brush, got {written.WorldGeometry.Count}.");
            Require(((OGBrush)written.WorldGeometry[0]).Faces.Count == 6, "The brush lost faces.");
            Require(written.PointEntities.Count == 1, $"Expected 1 point entity, got {written.PointEntities.Count}.");
            var entity = written.PointEntities[0];
            Require(entity.Origin.X == 16 && entity.Origin.Y == 32 && entity.Origin.Z == 24, "The entity moved: " + entity.Origin);
            return $"Quake map converted to Quake 3 and read back: 1 brush, 1 entity ({entity.Classname}).";
        }
        finally { directory.Delete(true); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
