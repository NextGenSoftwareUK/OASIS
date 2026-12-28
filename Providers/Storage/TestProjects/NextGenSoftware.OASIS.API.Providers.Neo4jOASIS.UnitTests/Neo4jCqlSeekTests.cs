using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using Provider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.UnitTests;

[TestClass]
public sealed class Neo4jCqlSeekTests
{
    private static string Source(Common.OASISResult<CosmicQuery<Holon>> query)
    {
        Assert.IsFalse(query.IsError, query.Message);
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var compiled = typeof(Provider).GetMethod("CompileCqlSource", any)!.MakeGenericMethod(typeof(Holon))
            .Invoke(null, new object?[] { query.Result, null, false })!;
        return (string)compiled.GetType().GetField("Source", any)!.GetValue(compiled)!;
    }

    [TestMethod]
    public void AConjunctiveEqualityStartsTheSourceFromAnIndex()
    {
        var id = Guid.NewGuid();
        StringAssert.Contains(Source(CosmicQuery<Holon>.Create().Where(h => h.Id == id)), "WHERE h.Id IN $");
        StringAssert.Contains(Source(CosmicQuery<Holon>.Create().Where(h => h.ParentHolonId == id && h.Name == "a")),
            "WHERE seek.f_ParentHolonId IN $");
    }

    [TestMethod]
    public void AnAlternativeOrAnUnindexedFieldAddsNoSeek()
    {
        var id = Guid.NewGuid();
        Assert.IsFalse(Source(CosmicQuery<Holon>.Create().Where(h => h.ParentHolonId == id || h.Name == "a")).Contains("COSMIC_SEEK"));
        Assert.IsFalse(Source(CosmicQuery<Holon>.Create().Where(h => h.Name == "a")).Contains("COSMIC_SEEK"));
    }
}
