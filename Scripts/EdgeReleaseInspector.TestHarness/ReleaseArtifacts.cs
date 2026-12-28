using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace EdgeReleaseInspector.TestHarness;

/// <summary>
/// A complete SqliteMvp release folder built from real files (packages, reports, archives, assemblies), and the real
/// inspector run over it as a process.
/// </summary>
public sealed class ReleaseArtifacts : IDisposable
{
    public static readonly string[] Packages =
    {
        "NextGenSoftware.OASIS.Contracts", "NextGenSoftware.OASIS.HyperDrive.Synchronization", "NextGenSoftware.OASIS.ONET",
        "NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS", "NextGenSoftware.OASIS.Edge.Runtime",
        "NextGenSoftware.OASIS.Edge.ONET.Runtime", "NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge"
    };

    private static readonly (string File, int Tests)[] Reports =
    {
        ("dna.trx", 12), ("core-hyperdrive.trx", 300), ("edge-store.trx", 31), ("edge-runtime.trx", 65), ("onet-sync.trx", 15),
        ("onet-peer-binding.trx", 5), ("offline-session-grants.trx", 13), ("hosted-sync-api.trx", 5),
        ("karma-weighting-policy.trx", 2), ("hosted-command-executor.trx", 3), ("web5-geohotspot-authority.trx", 16),
        ("quest-idempotency.trx", 4), ("hyperdrive-migration.trx", 7), ("hyperdrive-persistence.trx", 9),
        ("hyperdrive-ai.trx", 7), ("hyperdrive-predictive-failover.trx", 8), ("ogengine-edge-client.trx", 9),
        ("hosted-mongo-sync.trx", 42), ("hosted-mongo-process-kill.trx", 1)
    };

    private static readonly string[] UnityAssets =
    {
        "Runtime/Plugins/Managed/NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge.dll",
        "Runtime/Plugins/Managed/NextGenSoftware.OASIS.HyperDrive.Synchronization.dll",
        "Runtime/Plugins/Managed/NextGenSoftware.OASIS.Contracts.dll",
        "Runtime/Plugins/Android/libs/armeabi-v7a/libe_sqlite3.so", "Runtime/Plugins/Android/libs/arm64-v8a/libe_sqlite3.so",
        "Runtime/Plugins/Android/libs/x86/libe_sqlite3.so", "Runtime/Plugins/Android/libs/x86_64/libe_sqlite3.so",
        "Runtime/Plugins/Android/SecureSessionStore.java", "Runtime/Plugins/iOS/device/libe_sqlite3.a",
        "Runtime/Plugins/iOS/simulator/libe_sqlite3.a", "Runtime/Plugins/iOS/OASISEdgeKeychain.mm",
        "Runtime/Plugins/x86_64/e_sqlite3.dll", "Runtime/Plugins/Linux/x86_64/libe_sqlite3.so",
        "Runtime/Plugins/macOS/arm64/libe_sqlite3.dylib"
    };

    public string Root { get; } = Directory.CreateTempSubdirectory("edge-release-").FullName;
    public string Output => Path.Combine(Root, "artifacts");
    public string FullAssembly { get; } = typeof(ReleaseArtifacts).Assembly.Location;
    public string EdgeAssembly => Path.Combine(Root, "edge", "EdgeReleaseInspector.dll");

    public ReleaseArtifacts()
    {
        Directory.CreateDirectory(Output);
        Directory.CreateDirectory(Path.GetDirectoryName(EdgeAssembly)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "EdgeReleaseInspector.dll"), EdgeAssembly);
        WriteEdgeDependencies("Newtonsoft.Json/13.0.4");
        foreach (string id in Packages) WritePackage(id);
        foreach (var (file, tests) in Reports) WriteReport(file, tests, 0);
        WriteNativeProfile("edge", "Edge", withSqlite: true);
        WriteNativeProfile("remoteonly", "RemoteOnly", withSqlite: false);
        WriteUnityEvidence();
    }

    public void WriteEdgeDependencies(string library) => File.WriteAllText(Path.Combine(Root, "edge", "app.deps.json"),
        JsonSerializer.Serialize(new { libraries = new Dictionary<string, object> { [library] = new { type = "package" } } }));

    public void WriteReport(string file, int passed, int failed)
    {
        int total = passed + failed;
        File.WriteAllText(Path.Combine(Output, file),
            $"<TestRun><ResultSummary><Counters total=\"{total}\" executed=\"{total}\" passed=\"{passed}\" failed=\"{failed}\" /></ResultSummary></TestRun>");
    }

    private void WritePackage(string id)
    {
        using var archive = ZipFile.Open(Path.Combine(Output, id + ".1.0.0.nupkg"), ZipArchiveMode.Create);
        using var writer = new StreamWriter(archive.CreateEntry(id + ".nuspec").Open());
        writer.Write($"<package><metadata><id>{id}</id><version>1.0.0</version></metadata></package>");
    }

    private void WriteNativeProfile(string name, string profile, bool withSqlite)
    {
        byte[] library = System.Text.Encoding.UTF8.GetBytes("native library " + profile);
        using (var archive = ZipFile.Open(Path.Combine(Output, $"ogengine-native-{name}-win-x64.zip"), ZipArchiveMode.Create))
        {
            using (var stream = archive.CreateEntry("ogengine.dll").Open()) stream.Write(library);
            if (withSqlite)
                using (var stream = archive.CreateEntry("e_sqlite3.dll").Open()) stream.Write(library);
        }
        File.WriteAllText(Path.Combine(Output, $"ogengine-native-{name}-win-x64.json"), JsonSerializer.Serialize(new
        {
            profile, runtime = "win-x64", smokeTest = true, exportedSymbols = 3,
            sha256 = Convert.ToHexString(SHA256.HashData(library))
        }));
    }

    private void WriteUnityEvidence()
    {
        File.WriteAllText(Path.Combine(Output, "com.nextgensoftware.oasis.edge.tgz"), "package");
        string manifest = Path.Combine(Output, "unity-package-build-manifest.json");
        File.WriteAllText(manifest, JsonSerializer.Serialize(new { files = UnityAssets.Select(path => new { path }) }));
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(manifest)));
        File.WriteAllText(Path.Combine(Output, "unity-edge-validation.log"), "OASIS_EDGE_UNITY_PACKAGE_VALIDATION_PASSED manifest=" + hash);
        File.WriteAllText(Path.Combine(Output, "unity-edge-android-validation.log"), "OASIS_EDGE_ANDROID_BUILD_VALIDATION_PASSED manifest=" + hash);
        File.WriteAllText(Path.Combine(Output, "our-world-edge-integration.log"), "OASIS_OUR_WORLD_EDGE_INTEGRATION_VALIDATION_PASSED");
    }

    public Task<(int Code, string Error)> InspectAsync() =>
        RunAsync(FullAssembly, EdgeAssembly, Output, "0123abc", "Release", "SqliteMvp");

    public static async Task<(int Code, string Error)> RunAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "EdgeReleaseInspector.dll"));
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        string error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, error);
    }

    public void Dispose() => Directory.Delete(Root, true);
}
