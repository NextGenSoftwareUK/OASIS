#nullable disable
using System;
using System.Linq;

namespace NextGenSoftware.OASIS.TestSupport
{
    /// <summary>
    /// The owned loopback MongoDB replica set the native provider tests run against. CI (or a developer who owns a
    /// throwaway replica set) sets SUBSCRIPTION_TEST_MONGODB_URI; no port is hardcoded in a test, so another container
    /// on the default port never collides. A missing or non-loopback address fails the test with a clear message: a
    /// test never skips silently and never reaches a shared or hosted cluster. Compiled into every Providers unit and
    /// integration test project by the root Directory.Build.targets.
    /// </summary>
    internal static class NativeMongoEndpoint
    {
        internal const string VariableName = "SUBSCRIPTION_TEST_MONGODB_URI";

        internal static string Uri
        {
            get
            {
                var value = Environment.GetEnvironmentVariable(VariableName);
                if (string.IsNullOrWhiteSpace(value))
                    throw new InvalidOperationException(
                        VariableName + " is not set. These tests need the owned loopback MongoDB replica set that CI starts; " +
                        "set it to its connection string (for example mongodb://127.0.0.1:<port>/?replicaSet=<name>).");

                foreach (var host in Hosts(value))
                {
                    var name = host.StartsWith("[") ? host.Substring(0, host.IndexOf(']') + 1) : host.Split(':')[0];
                    if (name != "127.0.0.1" && name != "localhost" && name != "[::1]")
                        throw new InvalidOperationException(
                            VariableName + " must name a loopback MongoDB (found host '" + name + "'): these tests write real data " +
                            "and must never reach a shared or hosted cluster.");
                }

                return value;
            }
        }

        /// <summary>The port of the first host in the address.</summary>
        internal static int Port
        {
            get
            {
                var host = Hosts(Uri).First();
                var colon = host.LastIndexOf(':');
                return colon > host.LastIndexOf(']') && int.TryParse(host.Substring(colon + 1), out var port) ? port : 27017;
            }
        }

        private static string[] Hosts(string connection)
        {
            const string scheme = "mongodb://";
            if (!connection.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(VariableName + " must start with mongodb:// (loopback replica set).");
            var rest = connection.Substring(scheme.Length);
            var end = rest.IndexOfAny(new[] { '/', '?' });
            var authority = end < 0 ? rest : rest.Substring(0, end);
            var at = authority.LastIndexOf('@');
            if (at >= 0) authority = authority.Substring(at + 1);
            return authority.Split(',');
        }
    }
}
