using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MemcachedOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class MemcachedNativeDataTests
{
    [TestMethod]
    public async Task ExplicitKeysPageAndVirtuallyProjectUnmodifiedCacheItems()
    {
        Assert.IsTrue(int.TryParse(Environment.GetEnvironmentVariable("OASIS_TRACK4_MEMCACHED_PORT"), out var port)
            && port is > 0 and <= 65535, "The disposable Memcached fixture port is required.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var client = new TcpClient(AddressFamily.InterNetwork);
        await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
        using var stream = client.GetStream();
        var prefix = Guid.NewGuid().ToString("N");
        var alpha = prefix + ":alpha";
        var missing = prefix + ":missing";
        var hidden = prefix + ":hidden";
        var omega = prefix + ":omega";
        await SeedAsync(stream, alpha, Encoding.UTF8.GetBytes("application value"), timeout.Token);
        await SeedAsync(stream, hidden, [65], timeout.Token);
        await SeedAsync(stream, omega, [0, 255, 13, 10], timeout.Token);

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new MemcachedNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = $"memcached://127.0.0.1:{port}",
                ["keys"] = string.Join(',', omega, alpha, missing)
            };

            var sources = await reader.ListNativeDataSourcesAsync(connection, timeout.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("items", sources.Result.Single().Name);
            var page = await reader.ReadNativeRecordsAsync("items", null, 1, connection, timeout.Token);
            Assert.IsFalse(page.IsError, page.Message);
            Assert.AreEqual(alpha, page.Result.Records.Single().NativeKey);
            Assert.AreEqual("application value", page.Result.Records.Single().Fields["text"]);
            var next = await reader.ReadNativeRecordsAsync("items", page.Result.ContinuationToken, 1, connection, timeout.Token);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual(omega, next.Result.Records.Single().NativeKey);
            Assert.IsNull(next.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync("items", "key", omega, ["valueBase64", "flags"], 1, connection, timeout.Token);
            Assert.IsFalse(query.IsError, query.Message);
            Assert.AreEqual(omega, query.Result.Single().NativeKey);
            Assert.AreEqual("AP8NCg==", query.Result.Single().Fields["valueBase64"]);
            Assert.AreEqual(257L, query.Result.Single().Fields["flags"]);

            var excluded = await reader.QueryNativeRecordsAsync("items", "key", hidden, ["valueBase64"], 1, connection, timeout.Token);
            Assert.IsFalse(excluded.IsError, excluded.Message);
            Assert.AreEqual(0, excluded.Result.Count);
            var invalid = await reader.ListNativeDataSourcesAsync(new NativeConnection(connection) { ["keys"] = "unsafe key" }, timeout.Token);
            Assert.IsTrue(invalid.IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static async Task SeedAsync(NetworkStream stream, string key, byte[] payload, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"set {key} 257 60 {payload.Length}\r\n"), cancellationToken);
        await stream.WriteAsync(payload, cancellationToken);
        await stream.WriteAsync("\r\n"u8.ToArray(), cancellationToken);
        var reply = new byte[8];
        await stream.ReadExactlyAsync(reply, cancellationToken);
        Assert.AreEqual("STORED\r\n", Encoding.ASCII.GetString(reply));
    }
}
