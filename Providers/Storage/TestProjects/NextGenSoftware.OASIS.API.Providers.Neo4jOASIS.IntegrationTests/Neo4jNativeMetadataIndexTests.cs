using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using Provider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

[TestClass]
public class Neo4jNativeMetadataIndexTests
{
    private const string Index = "oasis_holon_metadata_tokens";

    [TestMethod]
    public async Task MetadataIndexCoversExistingDataAndServesTheLookup()
    {
        const string uri = "bolt://127.0.0.1:17687";
        Assert.AreEqual(uri, Environment.GetEnvironmentVariable("OASIS_OWNED_NEO4J_URI"));
        using var raw = GraphDatabase.Driver(uri, AuthTokens.Basic("neo4j", "oasis-local-test-only"));
        await using var session = raw.AsyncSession();
        var provider = new Provider(uri, "neo4j", "oasis-local-test-only");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        // Rows written before the index exists, including a value longer than a single indexed term may be.
        await (await session.RunAsync($"DROP INDEX {Index}")).ConsumeAsync();
        var marker = Guid.NewGuid().ToString("N");
        var longValue = new string('x', 40000);
        Holon Make(string name, object value) => new()
        {
            Id = Guid.NewGuid(), Name = name,
            MetaData = new Dictionary<string, object> { ["marker"] = marker, ["value"] = value }
        };
        var holons = new[] { Make("plain", "a b\\c\"d AND *"), Make("long", longValue), Make("case", "Value"), Make("number", 7) };
        foreach (var holon in holons)
        {
            var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }
        activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        async Task AssertFinds(string value, params Guid[] expected)
        {
            var found = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string> { ["marker"] = marker, ["value"] = value },
                MetaKeyValuePairMatchMode.All, loadChildren: false);
            Assert.IsFalse(found.IsError, found.Message);
            CollectionAssert.AreEquivalent(expected, found.Result.Select(row => row.Id).ToArray());
        }
        await AssertFinds("a b\\c\"d AND *", holons[0].Id);
        await AssertFinds(longValue, holons[1].Id);
        await AssertFinds("Value", holons[2].Id);
        await AssertFinds("value");
        await AssertFinds("7", holons[3].Id);
        var any = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string> { ["marker"] = marker, ["value"] = "none" },
            MetaKeyValuePairMatchMode.Any, loadChildren: false);
        Assert.IsFalse(any.IsError, any.Message);
        Assert.AreEqual(holons.Length, any.Result.Count());

        var planned = Provider.MetadataLookupQuery(new() { ["marker"] = marker }, MetaKeyValuePairMatchMode.All, HolonType.All);
        var summary = await (await session.RunAsync("EXPLAIN " + planned.Query, planned.Parameters)).ConsumeAsync();
        var operators = new List<string>();
        var arguments = new List<string>();
        void Walk(IPlan plan)
        {
            operators.Add(plan.OperatorType);
            arguments.AddRange(plan.Arguments.Values.Select(value => value?.ToString() ?? string.Empty));
            foreach (var child in plan.Children) Walk(child);
        }
        Walk(summary.Plan);
        var described = string.Join(";", operators) + " | " + string.Join(";", arguments);
        Assert.IsTrue(operators.Any(name => name.StartsWith("ProcedureCall", StringComparison.Ordinal)), described);
        StringAssert.Contains(described, "db.index.fulltext.queryNodes");
        Assert.IsFalse(operators.Any(name => name.StartsWith("NodeByLabelScan", StringComparison.Ordinal)
            || name.StartsWith("AllNodesScan", StringComparison.Ordinal)), described);

        foreach (var holon in holons)
            await provider.DeleteHolonAsync(holon.Id);
    }
}
