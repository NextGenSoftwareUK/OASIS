using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.FaunaOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class FaunaNativeDataTests
{
    [TestMethod]
    public async Task ImportsFaunaDocumentsAndVirtuallyProjectsTypedFields()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_FAUNA_NATIVE_ENDPOINT");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var origin) && origin.IsLoopback,
            "An isolated Fauna server is required.");
        var key = Environment.GetEnvironmentVariable("OASIS_FAUNA_NATIVE_SECRET");
        Assert.IsFalse(string.IsNullOrEmpty(key) || key == "secret", "A fixture-scoped database key is required.");

        using var client = new HttpClient { BaseAddress = origin };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        client.DefaultRequestHeaders.Add("X-Format", "simple");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));

        async Task<JsonElement> Query(string query)
        {
            using var response = await client.PostAsJsonAsync("query/1", new { query }, deadline.Token);
            response.EnsureSuccessStatusCode();
            using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(deadline.Token));
            Assert.IsFalse(result.RootElement.TryGetProperty("error", out _));
            return result.RootElement.GetProperty("data").Clone();
        }

        const string name = "TrackFourProducts";
        await Query("Collection.create({name:'TrackFourProducts'})");
        await Query("Collection.create({name:'TrackFourUnrelated'})");
        var created = await Query("TrackFourProducts.create({title:'Harbor chart',quantity:7})");
        var secondCreated = await Query("TrackFourProducts.create({title:'Bridge survey',quantity:18})");
        var expected = new[] { created.GetProperty("id").GetString(), secondCreated.GetProperty("id").GetString() };
        await Query("TrackFourUnrelated.create({title:'Other one'})");
        await Query("TrackFourUnrelated.create({title:'Other two'})");
        var otherPage = await Query("TrackFourUnrelated.all().pageSize(1)");
        var foreignCursor = otherPage.GetProperty("after").GetString();

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new FaunaNativeDataReader();
            var connection = new NativeConnection { ["endpoint"] = endpoint!, ["collection"] = name, ["apiKey"] = key! };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(name, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(name, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(name, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            CollectionAssert.AreEquivalent(expected,
                new[] { first.Result.Records.Single().NativeKey, second.Result.Records.Single().NativeKey });
            Assert.IsNull(second.Result.ContinuationToken);

            var projection = await reader.QueryNativeRecordsAsync(name, "quantity", 18L, ["title"], 1, connection, deadline.Token);
            Assert.IsFalse(projection.IsError, projection.Message);
            Assert.AreEqual(expected[1], projection.Result.Single().NativeKey);
            Assert.AreEqual("Bridge survey", projection.Result.Single().Fields["title"]);

            var refused = await reader.ReadNativeRecordsAsync(name, foreignCursor, 1, connection, deadline.Token);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", refused.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
