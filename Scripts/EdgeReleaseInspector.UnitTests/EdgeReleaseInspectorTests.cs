using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EdgeReleaseInspector.UnitTests
{
    /// <summary>Runs the real EdgeReleaseInspector tool as a process on a real assembly. Signed: Tess (Claude).</summary>
    [TestClass]
    public class EdgeReleaseInspectorTests
    {
        private string _work;
        private string _assembly;

        [TestInitialize]
        public void Setup()
        {
            _work = Path.Combine(Path.GetTempPath(), "eri-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_work);
            _assembly = Path.Combine(_work, "EdgeReleaseInspector.dll");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "EdgeReleaseInspector.dll"), _assembly);
        }

        [TestCleanup]
        public void Cleanup() { if (Directory.Exists(_work)) Directory.Delete(_work, true); }

        private (int Exit, string Err) Run(params string[] args)
        {
            var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "EdgeReleaseInspector.dll"));
            foreach (var a in args) info.ArgumentList.Add(a);
            using var process = Process.Start(info);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            Assert.IsTrue(process.WaitForExit(120000), "tool did not finish");
            return (process.ExitCode, error.Result);
        }

        [TestMethod]
        public void WrongArgumentCount_PrintsUsage()
        {
            var (exit, err) = Run("only-one");
            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(err, "Usage: EdgeReleaseInspector");
        }

        [TestMethod]
        public void UnknownProfile_IsRefused()
        {
            var (exit, err) = Run(_assembly, _assembly, Path.Combine(_work, "out"), "abc", "Release", "Bogus");
            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(err, "Unknown Edge release profile");
        }

        [TestMethod]
        public void MissingAssemblies_AreRefused()
        {
            var (exit, err) = Run(Path.Combine(_work, "nope.dll"), _assembly, Path.Combine(_work, "out"), "abc", "Release");
            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(err, "must exist before report generation");
        }

        [TestMethod]
        public void NoReleasePackages_FailsAfterWritingTheApiCompatibilityReport()
        {
            var output = Path.Combine(_work, "out");
            var (exit, err) = Run(_assembly, _assembly, output, "abc", "Release", "SqliteMvp");
            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(err, "missing required NuGet packages");
            StringAssert.Contains(err, "NextGenSoftware.OASIS.Contracts");

            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "api-compatibility.json")));
            Assert.AreEqual(1, report.RootElement.GetProperty("schemaVersion").GetInt32());
            Assert.AreEqual(0, report.RootElement.GetProperty("fullOnlyPublicMembers").GetArrayLength());
            Assert.AreEqual(0, report.RootElement.GetProperty("edgeOnlyPublicMembers").GetArrayLength());
        }

        [TestMethod]
        public void ServerOnlyLibraryInTheEdgeDependencyClosure_IsRefused()
        {
            var depsPath = Path.Combine(_work, "EdgeReleaseInspector.deps.json");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "EdgeReleaseInspector.deps.json"), depsPath);
            var deps = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(depsPath));
            deps["libraries"]["MailKit/4.0.0"] = new System.Text.Json.Nodes.JsonObject { ["type"] = "package" };
            File.WriteAllText(depsPath, deps.ToJsonString());
            var (exit, err) = Run(_assembly, _assembly, Path.Combine(_work, "out"), "abc", "Release");
            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(err, "full/server-only libraries: MailKit");
        }
    }
}
