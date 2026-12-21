using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.MatrixOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class MatrixNativeDataTests
{
    [TestMethod]
    public async Task ImportsAndVirtuallyMapsPlaintextRoomTimeline()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var origin = new Uri(Environment.GetEnvironmentVariable("OASIS_TRACK4_MATRIX_HOMESERVER")
            ?? throw new InvalidOperationException("The disposable Synapse CI endpoint is required."));
        Assert.IsTrue(origin.IsLoopback);
        var secret = Environment.GetEnvironmentVariable("OASIS_TRACK4_MATRIX_TOKEN")
            ?? throw new InvalidOperationException("The disposable Synapse CI token is required.");

        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = origin };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var created = await client.PostAsJsonAsync("_matrix/client/v3/createRoom", new { preset = "private_chat" });
        created.EnsureSuccessStatusCode();
        using var roomInfo = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var room = roomInfo.RootElement.GetProperty("room_id").GetString()!;

        async Task<string> PostMessage(string text)
        {
            var route = "_matrix/client/v3/rooms/" + Uri.EscapeDataString(room) + "/send/m.room.message/" + Guid.NewGuid().ToString("N");
            using var response = await client.PutAsJsonAsync(route, new { msgtype = "m.text", body = text });
            response.EnsureSuccessStatusCode();
            using var eventInfo = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return eventInfo.RootElement.GetProperty("event_id").GetString()!;
        }

        var firstId = await PostMessage("Tea");
        var secondId = await PostMessage("Coffee");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            INativeDataQueryProvider reader = new MatrixOASIS(origin.AbsoluteUri, "unused", room, new byte[32]);
            var connection = new NativeConnection { ["homeserver"] = origin.AbsoluteUri, ["accessToken"] = secret };
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(room, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(room, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var next = await reader.ReadNativeRecordsAsync(room, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual(secondId, next.Result.Records.Single().NativeKey);

            var query = await reader.QueryNativeRecordsAsync(room, "body", "Coffee", new[] { "messageType", "sender" }, 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var match = query.Result.Single();
            Assert.AreEqual(secondId, match.NativeKey);
            Assert.AreEqual("m.text", match.Fields["messageType"]);
            Assert.AreEqual(next.Result.Records.Single().Fields["sender"], match.Fields["sender"]);

            var denied = new NativeConnection(connection) { ["accessToken"] = "invalid-fixture-token" };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(room, null, 1, denied)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
