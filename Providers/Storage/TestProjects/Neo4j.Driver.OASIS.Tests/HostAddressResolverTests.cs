using System.Net;
using System.Net.Sockets;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver.Internal;
using Neo4j.Driver.Internal.Connector;

namespace Neo4j.Driver.Tests;

/// <summary>The OASIS host address resolver option: when set, it answers for every connection, and the default is unchanged.</summary>
[TestClass]
public sealed class HostAddressResolverTests
{
    [TestMethod]
    public async Task AConfiguredResolverAnswersForEveryHostAndTheSocketGoesToItsAddress()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var asked = new List<string>();
        var config = Config.Builder.WithHostAddressResolver((host, _) =>
        {
            lock (asked) asked.Add(host);
            return Task.FromResult(new[] { IPAddress.Loopback });
        }).WithEncryptionLevel(EncryptionLevel.None).Build();
        var uri = new Uri($"bolt://only-the-resolver-knows.invalid:{port}");
        var settings = new ConnectionSettings(uri, AuthTokens.None, config);

        Assert.IsInstanceOfType(settings.SocketSettings.HostResolver, typeof(DelegateHostResolver));
        var accepted = listener.AcceptSocketAsync();
        var client = new TcpSocketClient(settings.SocketSettings);
        await client.ConnectAsync(uri);
        using (var server = await accepted.WaitAsync(TimeSpan.FromSeconds(5))) Assert.IsTrue(server.Connected);
        await client.DisconnectAsync();

        // Literal addresses are answered by the resolver too, so it can refuse them.
        Assert.AreEqual(IPAddress.Loopback, (await settings.SocketSettings.HostResolver.ResolveAsync("10.0.0.5")).Single());
        CollectionAssert.AreEqual(new[] { "only-the-resolver-knows.invalid", "10.0.0.5" }, asked);
    }

    [TestMethod]
    public void WithoutAResolverTheSystemResolverIsKept()
    {
        var settings = new ConnectionSettings(new Uri("bolt://db.invalid:7687"), AuthTokens.None, Config.Builder.Build());
        Assert.IsInstanceOfType(settings.SocketSettings.HostResolver, typeof(DefaultHostResolver));
        Assert.IsNull(Config.Default.HostAddressResolver);
    }
}
