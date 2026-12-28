using System;
using System.IO;
using System.Linq;
using OGEditorSDK.IntegrationTests;
using OGEditorSDK.MapFormat;

// Writes real maps through every sample-capable adapter, reads them back and converts between formats.
// Exit 1 if any step loses data.
string directory = Directory.CreateTempSubdirectory("ogeditor-harness-").FullName;
int failures = 0;
void Check(string name, bool passed)
{
    Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {name}");
    if (!passed) failures++;
}

try
{
    foreach (var (format, extension, sample) in new[]
    {
        ("doom", "wad", SampleMaps.Sector()), ("udmf", "udmf", SampleMaps.Sector()), ("quake", "map", SampleMaps.Brush())
    })
    {
        var adapter = OGMapFormatRegistry.Instance.Get(format);
        string path = Path.Combine(directory, format + "." + extension);
        adapter.Write(sample, path);
        var read = adapter.Read(path);
        Check($"{format} round trip", read.WorldGeometry.Count == 1 && read.PointEntities.Count == 1);
    }

    var converter = new OGMapConverter();
    var toUdmf = converter.Convert(Path.Combine(directory, "doom.wad"), "doom", Path.Combine(directory, "c.udmf"), "udmf");
    Check("doom to udmf keeps the thing", toUdmf.Success &&
        OGMapFormatRegistry.Instance.Get("udmf").Read(toUdmf.OutputPath).PointEntities.SingleOrDefault()?.GetKey("type") == "3001");

    var toQuake = converter.Convert(Path.Combine(directory, "doom.wad"), "doom", Path.Combine(directory, "c.map"), "quake");
    Check("doom to quake keeps the position", toQuake.Success &&
        OGMapFormatRegistry.Instance.Get("quake").Read(toQuake.OutputPath).PointEntities.SingleOrDefault()?.Origin.X == 64);
}
finally { Directory.Delete(directory, true); }

Console.WriteLine($"{failures} failure(s)");
return failures == 0 ? 0 : 1;
