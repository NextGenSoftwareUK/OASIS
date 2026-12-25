using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.UnitTests;

[TestClass]
public class LanceDbContentCqlTests
{
    private static CosmicQuery<Holon> Query()
        => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.LanceDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(
                Guid.NewGuid(), ProviderType.LanceDBOASIS, new[] { Guid.NewGuid() }).Result).Result;

    private static string Filter(CosmicQuery<Holon> query)
    {
        var compiled = LanceDBCqlCompiler.CompileFilter(query, ProviderType.LanceDBOASIS);
        Assert.IsFalse(compiled.IsError, compiled.Message);
        return compiled.Result;
    }

    [TestMethod]
    public void ContentRowsCarryTypedTokensAndExposeChangedRecords()
    {
        const string record = "{\"Name\":\"A|\",\"MetaData\":{\"n\":-1,\"ok\":true,\"f\":1.5}}";
        var content = LanceDbContent.Content(record);
        Assert.IsTrue(LanceDbContent.IsCurrent(content, record));
        Assert.IsFalse(LanceDbContent.IsCurrent(content, record + " "));
        StringAssert.Contains(content, "|Fn=hg41g7C|");
        StringAssert.Contains(content, "|i6E=0" + new string('1', 63) + "|");
        StringAssert.Contains(content, "|b6F6B=1|");
        Assert.IsFalse(content.Contains("66="), "Fractions are not indexed.");
        Assert.AreEqual("cql0", LanceDbContent.Content("{\"Name\":\"" + new string('x', 70000) + "\"}"));
        Assert.IsTrue(LanceDbContent.IsHolonRecord("oasis/holon/" + Guid.NewGuid().ToString("N")));
        Assert.IsFalse(LanceDbContent.IsHolonRecord("oasis/version/holon/" + Guid.NewGuid().ToString("N") + "/0000000001"));
    }

    [TestMethod]
    public void PredicatesCompileToNativeFiltersWithoutRawOperandText()
    {
        Assert.AreEqual("(value LIKE '%|Fn=hg27g25|%')", Filter(Query().Where(h => h.Name == "'%").Result));
        Assert.AreEqual("(NOT (value LIKE '%|Fn=hg61|%'))", Filter(Query().Where(h => h.Name != "a").Result));
        Assert.AreEqual("(value LIKE '%|Fd=hg61%')", Filter(Query().Where(h => h.Description.StartsWith("a", StringComparison.Ordinal)).Result));
        Assert.AreEqual("(regexp_match(value, '[|]Fn=h(g[0-9A-F]{2})*g61[|]'))",
            Filter(Query().Where(h => h.Name.EndsWith("a", StringComparison.Ordinal)).Result));
        StringAssert.Contains(Filter(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "n") > 0L).Result), "(value LIKE '%|i6E=11%')");
        Assert.AreEqual("key IS NULL", Filter(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "n") > long.MaxValue).Result));
        Assert.IsTrue(LanceDBCqlCompiler.CompileFilter(Query().OrderBy(h => h.Name).Result, ProviderType.LanceDBOASIS).IsError);
        Assert.IsTrue(LanceDBCqlCompiler.CompileFilter(Query(), ProviderType.MongoDBOASIS).IsError);
    }
}
