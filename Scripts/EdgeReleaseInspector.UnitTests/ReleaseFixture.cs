using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EdgeReleaseInspector.UnitTests
{
    /// <summary>
    /// Builds a complete, real release evidence directory (packages, test reports, hApp, NativeAOT archives, Unity package and
    /// logs) in the exact shape the inspector reads, and runs the real tool on it. Shared by the unit tests, integration tests and
    /// harness. Signed: Tess (Claude).
    /// </summary>
    public sealed class ReleaseFixture : IDisposable
    {
        public static readonly string[] SqlitePackages =
        {
            "NextGenSoftware.OASIS.Contracts", "NextGenSoftware.OASIS.HyperDrive.Synchronization", "NextGenSoftware.OASIS.ONET",
            "NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS", "NextGenSoftware.OASIS.Edge.Runtime",
            "NextGenSoftware.OASIS.Edge.ONET.Runtime", "NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge"
        };

        public static readonly string[] HoloPackages =
            SqlitePackages.Concat(new[] { "NextGenSoftware.OASIS.API.Providers.HoloOASIS.Unity", "NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge" }).ToArray();

        private static readonly string[] BaseReports =
        {
            "dna", "core-hyperdrive", "edge-store", "edge-runtime", "onet-sync", "onet-peer-binding", "offline-session-grants",
            "hosted-sync-api", "karma-weighting-policy", "hosted-command-executor", "web5-geohotspot-authority", "quest-idempotency",
            "hyperdrive-migration", "hyperdrive-persistence", "hyperdrive-ai", "hyperdrive-predictive-failover", "ogengine-edge-client",
            "hosted-mongo-sync", "hosted-mongo-process-kill"
        };

        private static readonly string[] HoloReports = { "holonet-app-authentication", "holonet-auto-start", "holooasis-unity", "holooasis-edge" };

        public string Root { get; }
        public string Output { get; }
        public string FullAssembly { get; }
        public string EdgeAssembly { get; }
        public string ToolDll { get; }

        public ReleaseFixture(string toolDirectory)
        {
            ToolDll = Path.Combine(toolDirectory, "EdgeReleaseInspector.dll");
            if (!File.Exists(ToolDll)) throw new FileNotFoundException("The built tool is missing.", ToolDll);
            Root = Path.Combine(Path.GetTempPath(), "eri-fixture-" + Guid.NewGuid().ToString("N"));
            Output = Path.Combine(Root, "artifacts");
            Directory.CreateDirectory(Path.Combine(Root, "full"));
            Directory.CreateDirectory(Path.Combine(Root, "edge"));
            Directory.CreateDirectory(Output);
            FullAssembly = Path.Combine(Root, "full", "Full.dll");
            EdgeAssembly = Path.Combine(Root, "edge", "Edge.dll");
            File.Copy(ToolDll, FullAssembly);
            File.Copy(ToolDll, EdgeAssembly);
        }

        /// <summary>Writes every artifact a passing release needs for the profile.</summary>
        public ReleaseFixture WriteEverything(string profile)
        {
            var packages = profile == "HoloEnabled" ? HoloPackages : SqlitePackages;
            foreach (var id in packages) WritePackage(id, "1.2.3", "Dep.One:4.5.6");
            foreach (var name in BaseReports) WriteReport(name + ".trx");
            if (profile == "HoloEnabled")
            {
                foreach (var name in HoloReports) WriteReport(name + ".trx");
                WriteHApp(true);
            }
            WriteNative("edge", true);
            WriteNative("remoteonly", false);
            WriteUnity();
            return this;
        }

        public void WritePackage(string id, string version, params string[] dependencies)
        {
            using var stream = File.Create(Path.Combine(Output, id + "." + version + ".nupkg"));
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
            var entry = archive.CreateEntry(id + ".nuspec");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            var deps = string.Concat(dependencies.Select(d =>
            {
                var parts = d.Split(':');
                return $"<dependency id=\"{parts[0]}\" version=\"{parts[1]}\" />";
            }));
            writer.Write("<?xml version=\"1.0\"?><package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata>" +
                $"<id>{id}</id><version>{version}</version><dependencies><group>{deps}</group></dependencies></metadata></package>");
        }

        public void WriteReport(string file, int total = 1200, int executed = 1200, int passed = 1200, int failed = 0)
        {
            File.WriteAllText(Path.Combine(Output, file),
                "<?xml version=\"1.0\"?><TestRun xmlns=\"http://microsoft.com/schemas/VisualStudio/TeamTest/2010\"><ResultSummary outcome=\"Completed\">" +
                $"<Counters total=\"{total}\" executed=\"{executed}\" passed=\"{passed}\" failed=\"{failed}\" error=\"0\" timeout=\"0\" aborted=\"0\" " +
                "inconclusive=\"0\" passedButRunAborted=\"0\" notRunnable=\"0\" notExecuted=\"0\" disconnected=\"0\" warning=\"0\" completed=\"0\" " +
                "inProgress=\"0\" pending=\"0\" /></ResultSummary></TestRun>");
        }

        public void WriteHApp(bool matchingHash)
        {
            var happ = Path.Combine(Output, "oasis.happ");
            File.WriteAllBytes(happ, Encoding.UTF8.GetBytes("happ-bundle"));
            var hash = matchingHash ? Hash(happ) : new string('0', 64);
            File.WriteAllText(Path.Combine(Output, "holooasis-happ-build-manifest.json"),
                JsonSerializer.Serialize(new { sourceCommit = "abc123", artifactSha256 = hash }));
        }

        public void WriteNative(string profileName, bool withSqlite)
        {
            var dll = Encoding.UTF8.GetBytes("native-" + profileName);
            var archivePath = Path.Combine(Output, $"ogengine-native-{profileName}-win-x64.zip");
            using (var stream = File.Create(archivePath))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                using (var entry = archive.CreateEntry("ogengine.dll").Open()) entry.Write(dll);
                if (withSqlite) using (var entry = archive.CreateEntry("e_sqlite3.dll").Open()) entry.Write(new byte[] { 1 });
            }
            File.WriteAllText(Path.Combine(Output, $"ogengine-native-{profileName}-win-x64.json"), JsonSerializer.Serialize(new
            {
                profile = profileName == "edge" ? "Edge" : "RemoteOnly", runtime = "win-x64", smokeTest = true, exportedSymbols = 12,
                sha256 = Convert.ToHexString(SHA256.HashData(dll))
            }));
        }

        public void WriteUnity(IEnumerable<string> omitAssets = null)
        {
            string[] assets =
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
            var kept = assets.Except(omitAssets ?? Array.Empty<string>()).ToArray();
            File.WriteAllBytes(Path.Combine(Output, "com.nextgensoftware.oasis.edge.tgz"), new byte[] { 1, 2, 3 });
            var manifestPath = Path.Combine(Output, "unity-package-build-manifest.json");
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(new { files = kept.Select(x => new { path = x }).ToArray() }));
            var hash = Hash(manifestPath);
            File.WriteAllText(Path.Combine(Output, "unity-edge-validation.log"), "OASIS_EDGE_UNITY_PACKAGE_VALIDATION_PASSED manifest=" + hash);
            File.WriteAllText(Path.Combine(Output, "unity-edge-android-validation.log"), "OASIS_EDGE_ANDROID_BUILD_VALIDATION_PASSED manifest=" + hash);
            File.WriteAllText(Path.Combine(Output, "our-world-edge-integration.log"), "OASIS_OUR_WORLD_EDGE_INTEGRATION_VALIDATION_PASSED");
        }

        public (int Exit, string Out, string Err) Run(string profile = null, string commit = "abc123")
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            info.ArgumentList.Add(ToolDll);
            foreach (var arg in new[] { FullAssembly, EdgeAssembly, Output, commit, "Release" }) info.ArgumentList.Add(arg);
            if (profile != null) info.ArgumentList.Add(profile);
            using var process = Process.Start(info);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(180000)) { process.Kill(true); throw new TimeoutException("EdgeReleaseInspector did not finish."); }
            return (process.ExitCode, output.Result, error.Result);
        }

        public static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

        public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
    }
}
