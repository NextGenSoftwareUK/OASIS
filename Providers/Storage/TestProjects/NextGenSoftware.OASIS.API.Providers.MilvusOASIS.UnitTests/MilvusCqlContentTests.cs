using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MilvusOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MilvusOASIS.UnitTests;

[TestClass]
public class MilvusCqlContentTests
{
    private static CosmicQuery<Holon> Query()
        => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.MilvusOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(
                Guid.NewGuid(), ProviderType.MilvusOASIS, new[] { Guid.NewGuid() }).Result).Result;

    private static string Filter(CosmicQuery<Holon> query)
    {
        var filter = MilvusCqlCompiler.CompileFilter(query, ProviderType.MilvusOASIS);
        Assert.IsFalse(filter.IsError, filter.Message);
        return filter.Result;
    }

    [TestMethod]
    public void TextIsByteEncodedSoWildcardsAndQuotesStayLiteral()
    {
        Assert.AreEqual("(json_contains(cql[\"t\"], \"Fn\") and cql[\"Fn\"] == \"hg41\")", Filter(Query().Where(h => h.Name == "A").Result));
        Assert.AreEqual("(cql[\"Fn\"] like \"%g25g5Fg22g5C%\")",
            Filter(Query().Where(h => h.Name.Contains("%_\"\\", StringComparison.Ordinal)).Result));
        Assert.AreEqual("(cql[\"Fn\"] like \"hgC3gA9%\")",
            Filter(Query().Where(h => h.Name.StartsWith("\u00e9", StringComparison.Ordinal)).Result));
    }

    [TestMethod]
    public void NegationTestsPresenceExplicitly()
    {
        Assert.AreEqual("(not json_contains(cql[\"t\"], \"Fn\") or cql[\"Fn\"] != \"hg41\")",
            Filter(Query().Where(h => h.Name != "A").Result));
        Assert.AreEqual("(json_contains(cql[\"t\"], \"i72616E6B\") and cql[\"i72616E6B\"] != 1)",
            Filter(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 1).Result));
    }

    [TestMethod]
    public void OrderingIsRefused()
        => Assert.IsTrue(MilvusCqlCompiler.CompileFilter(Query().OrderBy(h => h.Name).Result, ProviderType.MilvusOASIS).IsError);

    [TestMethod]
    public void ContentKeepsTypedDomainsApart()
    {
        using var content = JsonDocument.Parse(MilvusCqlCompiler.Content(
            "{\"Name\":\"A\",\"Description\":null,\"MetaData\":{\"rank\":\"1\",\"ripe\":true,\"size\":2,\"ratio\":0.5}}").ToJsonString());
        var root = content.RootElement;
        Assert.AreEqual(1, root.GetProperty("v").GetInt32());
        Assert.AreEqual("hg41", root.GetProperty("Fn").GetString());
        Assert.AreEqual("hg31", root.GetProperty("s72616E6B").GetString());
        Assert.IsTrue(root.GetProperty("b72697065").GetBoolean());
        Assert.AreEqual(2L, root.GetProperty("i73697A65").GetInt64());
        CollectionAssert.AreEquivalent(new[] { "Fn", "s72616E6B", "b72697065", "i73697A65" },
            root.GetProperty("t").EnumerateArray().Select(item => item.GetString()).ToArray());
    }

    [TestMethod]
    public void OversizedContentIsMarkedUnindexed()
        => Assert.AreEqual("{\"v\":0}", MilvusCqlCompiler.Content("{\"Name\":\"" + new string('a', 30000) + "\"}").ToJsonString());
}
