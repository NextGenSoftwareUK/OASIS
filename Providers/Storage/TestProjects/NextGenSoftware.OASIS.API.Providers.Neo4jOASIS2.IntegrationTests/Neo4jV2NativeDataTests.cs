using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS2.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class Neo4jV2NativeDataTests
{
    [TestMethod]
    public async Task CompatibilityPackageReadsAndProjectsCallerOwnedNodes()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_NEO4J_URI");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            && uri.IsLoopback && uri.Scheme == "bolt", "A disposable loopback Neo4j fixture is required.");
        var password = Environment.GetEnvironmentVariable("OASIS_TRACK4_NEO4J_PASSWORD");
        Assert.IsFalse(string.IsNullOrWhiteSpace(password), "The fixture password is required.");
        var label = "Track4Fixture_" + Guid.NewGuid().ToString("N");
        using var driver = GraphDatabase.Driver(uri!, AuthTokens.Basic("neo4j", password));
        await using var session = driver.AsyncSession();
        await (await session.RunAsync($"CREATE (:{label} {{code:'blue', rank:7}}), (:{label} {{code:'green', rank:9}})"))
            .ConsumeAsync();

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new global::NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS2(
                endpoint!, "neo4j", password!);
            Assert.AreEqual(ProviderType.Neo4jOASIS, reader.NativeDataProviderType);
            var connection = new NativeConnection
            {
                ["uri"] = endpoint!,
                ["username"] = "neo4j",
                ["password"] = password!,
                ["database"] = "neo4j",
                ["labels"] = label
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(label, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(label, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(label, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.IsNull(second.Result.ContinuationToken);
            var nodes = first.Result.Records.Concat(second.Result.Records).ToArray();
            Assert.AreEqual(2, nodes.Select(node => node.NativeKey).Distinct().Count());

            var query = await reader.QueryNativeRecordsAsync(label, "code", "green", new[] { "rank" }, 2, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var green = nodes.Single(node => (string)node.Fields["code"] == "green");
            var projected = query.Result.Single();
            Assert.AreEqual(green.NativeKey, projected.NativeKey);
            Assert.AreEqual(9L, projected.Fields["rank"]);
            Assert.IsFalse(projected.Fields.ContainsKey("code"));
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await (await session.RunAsync($"MATCH (node:{label}) DELETE node")).ConsumeAsync();
        }
    }
}
