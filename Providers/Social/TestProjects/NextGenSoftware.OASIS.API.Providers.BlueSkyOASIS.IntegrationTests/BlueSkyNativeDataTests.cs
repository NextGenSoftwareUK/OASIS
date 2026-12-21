using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.BlueSkyOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class BlueSkyNativeDataTests
{
    [TestMethod]
    public async Task ReadsOwnedPdsPostsByOriginalAtUriAndVirtuallyProjectsApplicationFields()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_BLUESKY");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var pds)
            && pds.IsLoopback && pds.Scheme == "http", "The isolated PDS is required.");
        var password = Environment.GetEnvironmentVariable("OASIS_TRACK4_BLUESKY_PASSWORD");
        Assert.IsFalse(string.IsNullOrWhiteSpace(password), "The disposable PDS account password is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        using var publisher = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = pds
        };
        using var session = await SendAsync(publisher, "com.atproto.server.createSession",
            new { identifier = "oasis-async.test", password }, deadline.Token);
        var repo = session.RootElement.GetProperty("did").GetString()!;
        publisher.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.RootElement.GetProperty("accessJwt").GetString());
        const string collection = "app.bsky.feed.post";
        const string alpha = "Owned application post alpha";
        const string omega = "Owned application post omega";
        using var firstWrite = await SendAsync(publisher, "com.atproto.repo.createRecord", new
        {
            repo, collection, record = new Dictionary<string, string>
            {
                ["$type"] = collection, ["text"] = alpha, ["createdAt"] = "2026-12-01T00:00:00Z"
            }
        }, deadline.Token);
        using var secondWrite = await SendAsync(publisher, "com.atproto.repo.createRecord", new
        {
            repo, collection, record = new Dictionary<string, string>
            {
                ["$type"] = collection, ["text"] = omega, ["createdAt"] = "2026-12-01T00:00:01Z"
            }
        }, deadline.Token);
        var expected = new[] { firstWrite, secondWrite }.ToDictionary(
            item => item.RootElement.GetProperty("uri").GetString()!,
            item => item.RootElement.GetProperty("cid").GetString()!);

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new BlueSkyNativeDataReader();
            var connection = new NativeConnection { ["endpoint"] = endpoint!, ["repoDid"] = repo, ["collection"] = collection };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(collection, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(collection, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(collection, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            var records = first.Result.Records.Concat(second.Result.Records).ToArray();
            CollectionAssert.AreEquivalent(expected.Keys.ToArray(), records.Select(record => record.NativeKey).ToArray());
            foreach (var record in records)
                Assert.AreEqual(expected[record.NativeKey], record.Fields["$recordCid"]);

            var query = await reader.QueryNativeRecordsAsync(collection, "text", omega, ["createdAt"], 1, connection, deadline.Token);
            Assert.IsFalse(query.IsError, query.Message);
            Assert.AreEqual(secondWrite.RootElement.GetProperty("uri").GetString(), query.Result.Single().NativeKey);
            Assert.AreEqual("2026-12-01T00:00:01Z", query.Result.Single().Fields["createdAt"]);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static async Task<JsonDocument> SendAsync(HttpClient client, string method, object body, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("xrpc/" + method, body, token);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
    }
}
