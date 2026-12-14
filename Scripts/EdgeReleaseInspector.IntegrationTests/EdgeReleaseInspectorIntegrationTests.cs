using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EdgeReleaseInspector.UnitTests
{
    /// <summary>End to end: a full release evidence directory goes in, and every checksum in the output matches the real files. Signed: Tess (Claude).</summary>
    [TestClass]
    public class EdgeReleaseInspectorIntegrationTests
    {
        [DataTestMethod, TestCategory("Integration")]
        [DataRow("SqliteMvp")]
        [DataRow("HoloEnabled")]
        public void EveryChecksumInTheOutputMatchesTheFileOnDisk(string profile)
        {
            using var fixture = new ReleaseFixture(AppContext.BaseDirectory).WriteEverything(profile);
            var (exit, _, err) = fixture.Run(profile);
            Assert.AreEqual(0, exit, err);
            var lines = File.ReadAllLines(Path.Combine(fixture.Output, "SHA256SUMS.txt"));
            Assert.IsTrue(lines.Length > 20, "the checksum list is unexpectedly short");
            foreach (var line in lines)
            {
                var parts = line.Split("  ", 2);
                Assert.AreEqual(ReleaseFixture.Hash(Path.Combine(fixture.Output, parts[1])), parts[0], parts[1]);
            }
            Assert.IsTrue(lines.Any(x => x.EndsWith("  acceptance-report.json")));
        }

        [TestMethod, TestCategory("Integration")]
        public void ReRunningOnTheSameEvidenceStillPasses()
        {
            using var fixture = new ReleaseFixture(AppContext.BaseDirectory).WriteEverything("SqliteMvp");
            Assert.AreEqual(0, fixture.Run("SqliteMvp").Exit);
            Assert.AreEqual(0, fixture.Run("SqliteMvp").Exit);
        }
    }
}
