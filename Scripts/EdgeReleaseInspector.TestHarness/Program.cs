using EdgeReleaseInspector.TestHarness;

// Runs the real inspector over a complete release folder and checks the reports it writes. Exit 1 on any failure.
using var release = new ReleaseArtifacts();
var (code, error) = await release.InspectAsync();
if (code != 0)
{
    Console.Error.WriteLine("FAIL the inspector rejected a complete release: " + error);
    return 1;
}
foreach (string file in new[] { "api-compatibility.json", "sbom.spdx.json", "acceptance-report.json", "SHA256SUMS.txt" })
    if (!File.Exists(Path.Combine(release.Output, file)))
    {
        Console.Error.WriteLine("FAIL missing " + file);
        return 1;
    }
Console.WriteLine("PASS");
return 0;
