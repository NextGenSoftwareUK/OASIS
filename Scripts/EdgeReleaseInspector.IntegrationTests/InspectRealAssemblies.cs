using System.Diagnostics;
using System.Text.Json;

namespace EdgeReleaseInspector.IntegrationTests;

/// <summary>
/// Runs the real inspector process on the real Full and Edge Native Endpoint builds with an artifact folder that holds no
/// release packages. It must compare the two public APIs, accept the Edge dependency closure and then refuse the release.
/// A complete passing run needs the signed release evidence that only the Edge release pipeline produces.
/// </summary>
public static class InspectRealAssemblies
{
    public sealed record Outcome(int ExitCode, string Errors, int EdgeMembers, int FullMembers, bool WroteAcceptance);

    public static async Task<Outcome> RunAsync()
    {
        const string name = "NextGenSoftware.OASIS.API.Native.Integrated.EndPoint";
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "The OASIS.sln"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("Run from inside the OASIS repository.");
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        string Built(string project, string framework, string assembly) => Path.Combine(root.FullName,
            project, "bin", configuration, framework, assembly + ".dll");
        var output = Directory.CreateTempSubdirectory("oasis-release-inspector-it-");
        try
        {
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var argument in new[]
            {
                Built(Path.Combine("Scripts", "EdgeReleaseInspector"), "net10.0", "EdgeReleaseInspector"),
                Built(Path.Combine("Native EndPoint", name), "net10.0", name),
                Built(Path.Combine("Native EndPoint", name + ".Edge"), "net8.0", name + ".Edge"),
                output.FullName, "integration-test", configuration, "SqliteMvp"
            }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            var normal = process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            await normal;
            var report = Path.Combine(output.FullName, "api-compatibility.json");
            int edge = 0, full = 0;
            if (File.Exists(report))
            {
                using var json = JsonDocument.Parse(await File.ReadAllTextAsync(report));
                edge = json.RootElement.GetProperty("edgePublicMemberCount").GetInt32();
                full = json.RootElement.GetProperty("fullPublicMemberCount").GetInt32();
            }
            return new Outcome(process.ExitCode, await errors, edge, full,
                File.Exists(Path.Combine(output.FullName, "acceptance-report.json")));
        }
        finally { output.Delete(true); }
    }
}
