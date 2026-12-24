using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Edge.ONET.Runtime.IntegrationTests
{
    [TestClass]
    public class ReachableListenerGuardTests
    {
        // Windows asks the person at the PC to allow any test host that listens beyond loopback.
        [TestMethod]
        public void NoSourceInThisProjectListensOnEveryInterface()
        {
            var reachable = new Regex(@"IPAddress\.(Any|IPv6Any)\b|ListenAnyIP|https?://(0\.0\.0\.0|\*|\+)[:/]|new\s+UdpClient\s*\(\s*\d|new\s+TcpNearbyLink\s*\((?![^;]*listenAddress)");
            var project = Path.GetDirectoryName(SourcePath())!;
            var offenders = Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                .Where(file => Path.GetFileName(file) != Path.GetFileName(SourcePath()))
                .Where(file => reachable.IsMatch(File.ReadAllText(file)))
                .Select(Path.GetFileName)
                .ToList();

            Assert.IsTrue(offenders.Count == 0, "Listen on IPAddress.Loopback in: " + string.Join(", ", offenders));
        }

        private static string SourcePath([CallerFilePath] string path = "") => path;
    }
}
