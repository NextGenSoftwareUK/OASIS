using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// The owned loopback MongoDB replica set the native HyperDrive tests run against. CI (or a developer who owns a
/// throwaway replica set) sets SUBSCRIPTION_TEST_MONGODB_URI; no port is hardcoded in a test, so another container on
/// the default port never collides. A missing or non-loopback address fails the test with a clear message: a test never
/// skips silently, and never reaches a shared or hosted cluster.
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
                    $"{VariableName} is not set. These tests need the owned loopback MongoDB replica set that CI starts; " +
                    "set it to its connection string (for example mongodb://127.0.0.1:<port>/?replicaSet=<name>).");

            var url = MongoUrl.Create(value);
            foreach (var server in url.Servers)
            {
                var host = server.Host;
                if (host != "127.0.0.1" && host != "localhost" && host != "::1" && host != "[::1]")
                    throw new InvalidOperationException(
                        $"{VariableName} must name a loopback MongoDB (found host '{host}'): these tests write real data " +
                        "and must never reach a shared or hosted cluster.");
            }

            return value;
        }
    }

    internal static int Port => MongoUrl.Create(Uri).Server.Port;
}
