using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using CosmicCqlDemo;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NostrOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class NostrNativeCqlTests
{
    private const string Relay = "wss://nos.lol/";
    private const string Author = "3bf0c63fcb93463407af97a5e5ee64fa883d107ef9e558472c4eb9aaaefa459d";

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task SignedPublicEventsRunIdentityLookupThreeAndTwo()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var events = await ThreeEventIdsAsync(deadline.Token);
        var catalogue = Path.Combine(Path.GetTempPath(), "oasis-nostr-cql-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await File.WriteAllTextAsync(catalogue, JsonSerializer.Serialize(
                new { schema = 1, relayUrl = Relay, eventIds = events, sourceOwner = Guid.NewGuid() }), deadline.Token);
            var (full, subset) = await NostrPublicWalkthrough.RunAsync(catalogue, Console.Out, deadline.Token);
            Assert.AreEqual(3, full);
            Assert.AreEqual(2, subset);
        }
        finally { File.Delete(catalogue); }
    }

    /// <summary>Reads the IDs of three published text notes straight from the relay, independently of the provider.</summary>
    private static async Task<string[]> ThreeEventIdsAsync(CancellationToken token)
    {
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(Relay), token);
        var request = "[\"REQ\",\"cql\",{\"kinds\":[1],\"authors\":[\"" + Author + "\"],\"limit\":3}]";
        await socket.SendAsync(Encoding.UTF8.GetBytes(request), WebSocketMessageType.Text, true, token);
        var ids = new List<string>();
        var buffer = new byte[16384];
        while (ids.Count < 3)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult received;
            do
            {
                received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                message.Write(buffer, 0, received.Count);
                if (message.Length > 262144) throw new InvalidDataException("Relay message too large.");
            } while (!received.EndOfMessage);
            using var document = JsonDocument.Parse(message.ToArray());
            var kind = document.RootElement[0].GetString();
            if (kind == "EOSE") break;
            if (kind == "EVENT") ids.Add(document.RootElement[2].GetProperty("id").GetString()!);
        }
        Assert.AreEqual(3, ids.Count, "The relay did not return three notes.");
        return ids.ToArray();
    }
}
