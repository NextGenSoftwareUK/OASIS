using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MarqoOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class MarqoNativeDataTests
{
    [TestMethod]
    public async Task ImportsExactIndexDocumentsAndVirtuallyProjectsTypedFields()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_MARQO");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var origin) && origin.IsLoopback,
            "A disposable Marqo server is required.");

        var index = "track4-" + Guid.NewGuid().ToString("N");
        using var http = new HttpClient { BaseAddress = origin };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var created = await http.PostAsJsonAsync("indexes/" + index, new
        {
            type = "unstructured",
            model = "no_model",
            modelProperties = new { type = "no_model", dimensions = 2 }
        }, deadline.Token);
        Assert.IsTrue(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(deadline.Token));

        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            using var seeded = await http.PostAsJsonAsync($"indexes/{index}/documents", new
            {
                tensorFields = Array.Empty<string>(),
                documents = new[]
                {
                    new { _id = "doc-a", title = "Harbor report", pages = 12 },
                    new { _id = "doc-b", title = "Field report", pages = 27 }
                }
            }, deadline.Token);
            Assert.IsTrue(seeded.IsSuccessStatusCode, await seeded.Content.ReadAsStringAsync(deadline.Token));
            using var receipt = JsonDocument.Parse(await seeded.Content.ReadAsByteArrayAsync(deadline.Token));
            Assert.IsFalse(receipt.RootElement.GetProperty("errors").GetBoolean());
            Assert.AreEqual(2, receipt.RootElement.GetProperty("items").GetArrayLength());

            var reader = new MarqoNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = endpoint!,
                ["indexName"] = index,
                ["documentIds"] = JsonSerializer.Serialize(new[] { "doc-b", "doc-a" })
            };

            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(index, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(index, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("doc-a", first.Result.Records.Single().NativeKey);
            Assert.AreEqual(12L, first.Result.Records.Single().Fields["pages"]);
            Assert.AreEqual("doc-a", first.Result.ContinuationToken);

            var second = await reader.ReadNativeRecordsAsync(index, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("doc-b", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var projection = await reader.QueryNativeRecordsAsync(index, "pages", 27L, ["title"], 1, connection, deadline.Token);
            Assert.IsFalse(projection.IsError, projection.Message);
            Assert.AreEqual("doc-b", projection.Result.Single().NativeKey);
            Assert.AreEqual("Field report", projection.Result.Single().Fields["title"]);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
            using var removed = await http.DeleteAsync("indexes/" + index, CancellationToken.None);
            Assert.IsTrue(removed.IsSuccessStatusCode, await removed.Content.ReadAsStringAsync());
        }
    }
}
