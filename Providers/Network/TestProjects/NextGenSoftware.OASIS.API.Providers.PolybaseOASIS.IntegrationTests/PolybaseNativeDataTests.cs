using System.Net.Http.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.PolybaseOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class PolybaseNativeDataTests
{
    private const string Collection = "track4/Person";
    private const string Endpoint = "http://127.0.0.1:18084/";

    [TestMethod]
    public async Task ImportsNativePagesAndProjectsTypedRecordsFromSelfHostedPolybase()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        using var client = new HttpClient { BaseAddress = new Uri(Endpoint) };
        const string schema = """
            @public
            collection Person {
                id: string;
                name: string;
                active: boolean;
                constructor (id: string, name: string, active: boolean) {
                    this.id = id;
                    this.name = name;
                    this.active = active;
                }
            }
            """;
        await InsertAsync(client, "Collection", [Collection, schema]);
        await InsertAsync(client, Collection, ["a", "Ada", false]);
        await InsertAsync(client, Collection, ["b", "Bert", true]);
        await InsertAsync(client, Collection, ["c", "Cora", false]);

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new PolybaseNativeDataReader();
            var connection = new NativeConnection { ["endpoint"] = Endpoint, ["collectionId"] = Collection };
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(Collection, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(Collection, null, 2, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(2, first.Result.Records.Count);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(Collection, first.Result.ContinuationToken, 2, connection);
            Assert.IsFalse(second.IsError, second.Message);
            CollectionAssert.AreEquivalent(new[] { "a", "b", "c" },
                first.Result.Records.Concat(second.Result.Records).Select(record => record.NativeKey).ToArray());
            Assert.IsNull(second.Result.ContinuationToken);

            var mapped = await reader.QueryNativeRecordsAsync(Collection, "active", true, ["name", "active"], 2, connection);
            Assert.IsFalse(mapped.IsError, mapped.Message);
            var person = mapped.Result.Single();
            Assert.AreEqual("b", person.NativeKey);
            Assert.AreEqual("Bert", person.Fields["name"]);
            Assert.AreEqual(true, person.Fields["active"]);

            var other = new NativeConnection(connection) { ["collectionId"] = "track4/Other" };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync("track4/Other", first.Result.ContinuationToken, 2, other)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static async Task InsertAsync(HttpClient client, string collection, object[] args)
    {
        using var response = await client.PostAsJsonAsync(
            "v0/collections/" + Uri.EscapeDataString(collection) + "/records", new { args });
        Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }
}
