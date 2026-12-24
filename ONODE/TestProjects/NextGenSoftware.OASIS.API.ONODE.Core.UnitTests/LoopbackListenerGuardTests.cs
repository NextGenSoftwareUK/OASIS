using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    public class LoopbackListenerGuardTests
    {
        [Fact]
        public void TheOnetResponderListensOnLoopbackUnderTest()
        {
            var node = new ONETProtocol(storageProvider: null) { ListenPort = 0 };
            var type = typeof(ONETProtocol);
            type.GetMethod("StartPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(node, null);
            try
            {
                var listener = (TcpListener)type.GetField("_pingResponderListener", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(node)!;
                IPAddress.IsLoopback(((IPEndPoint)listener.LocalEndpoint).Address).Should().BeTrue();
            }
            finally { type.GetMethod("StopPingResponder", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(node, null); }
        }

        // Windows asks the person at the PC to allow any test host that listens beyond loopback.
        [Fact]
        public void NoOnodeSourceOrUnitTestOpensAReachableListenerItself()
        {
            var tests = Path.GetDirectoryName(SourcePath())!;
            var core = Path.GetFullPath(Path.Combine(tests, "..", "..", "NextGenSoftware.OASIS.API.ONODE.Core"));
            var reachable = new Regex(@"(TcpListener|UdpClient|IPEndPoint)\s*\(\s*(System\.Net\.)?IPAddress\.(Any|IPv6Any)|new\s+UdpClient\s*\(\s*\d");

            var offenders = new[] { core, tests }
                .SelectMany(root => Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
                .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                .Where(file => Path.GetFileName(file) != Path.GetFileName(SourcePath()))
                .Where(file => reachable.IsMatch(File.ReadAllText(file)))
                .Select(Path.GetFileName);

            offenders.Should().BeEmpty("listen on ONETListenAddress.Resolve(dna) instead");
        }

        private static string SourcePath([CallerFilePath] string path = "") => path;
    }
}
