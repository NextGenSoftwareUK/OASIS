using System;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.DNA;

namespace OasisDnaTrim.UnitTests
{
    /// <summary>Runs the real OasisDnaTrim tool as a process on real DNA JSON. Signed: Tess (Claude).</summary>
    [TestClass]
    public class OasisDnaTrimTests
    {
        private static (int Exit, string Out, string Err) Run(string stdin)
        {
            var dll = Path.Combine(AppContext.BaseDirectory, "OasisDnaTrim.dll");
            Assert.IsTrue(File.Exists(dll), dll);
            var info = new ProcessStartInfo("dotnet", "\"" + dll + "\"")
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
            };
            using var process = Process.Start(info);
            process.StandardInput.Write(stdin);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            Assert.IsTrue(process.WaitForExit(60000), "tool did not finish");
            return (process.ExitCode, output.Result, error.Result);
        }

        [TestMethod]
        public void DefaultsOnlyDnaTrimsToAnEmptyObject()
        {
            var full = JsonConvert.SerializeObject(new OASISDNA());
            var (exit, output, error) = Run(full);
            Assert.AreEqual(0, exit, error);
            Assert.AreEqual("{}", output);
            StringAssert.Contains(error, "trimmed 2");
        }

        [TestMethod]
        public void ChangedValuesAreKeptAndLoadTheSame()
        {
            var dna = JObject.Parse(JsonConvert.SerializeObject(new OASISDNA()));
            dna["OASIS"]["StatsCacheTtlSeconds"] = 999;
            var (exit, output, error) = Run(dna.ToString());
            Assert.AreEqual(0, exit, error);
            var trimmed = JObject.Parse(output);
            Assert.AreEqual(999, (int)trimmed["OASIS"]["StatsCacheTtlSeconds"]);
            Assert.AreEqual(1, ((JObject)trimmed["OASIS"]).Count);
            var loaded = JsonConvert.DeserializeObject<OASISDNA>(output);
            Assert.AreEqual(999, loaded.OASIS.StatsCacheTtlSeconds);
        }

        [TestMethod]
        public void UnknownSectionsAreKept()
        {
            var dna = JObject.Parse(JsonConvert.SerializeObject(new OASISDNA()));
            dna["SomethingElse"] = new JObject { ["a"] = 1 };
            var (exit, output, _) = Run(dna.ToString());
            Assert.AreEqual(0, exit);
            Assert.AreEqual(1, (int)JObject.Parse(output)["SomethingElse"]["a"]);
        }

        [TestMethod]
        public void InvalidJsonFailsWithoutWritingOutput()
        {
            var (exit, output, _) = Run("not json");
            Assert.AreNotEqual(0, exit);
            Assert.AreEqual("", output);
        }
    }
}
