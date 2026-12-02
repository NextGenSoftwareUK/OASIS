using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    // Q57: the three stores compare text by ordinal code points only. Culture-sensitive comparison has
    // no native equivalent on MongoDB, SQLite and Neo4j together, so it must be refused when the query is
    // built, never approximated by ordinal or evaluated client-side. Ordinal forms stay admitted.
    [TestMethod]
    public void CultureSpecificTextComparisonsAreRefusedWhileOrdinalFormsAreAdmitted()
    {
        var root = CosmicQuery<Holon>.Create();
        Assert.IsFalse(root.IsError, root.Message);
        var query = root.Result;
        Assert.IsTrue(query.Where(row => row.Name.Equals("value", StringComparison.CurrentCulture)).IsError, "Equals CurrentCulture");
        Assert.IsTrue(query.Where(row => row.Name.StartsWith("value", StringComparison.CurrentCulture)).IsError, "StartsWith CurrentCulture");
        Assert.IsTrue(query.Where(row => row.Name.Contains("value", StringComparison.CurrentCulture)).IsError, "Contains CurrentCulture");
        Assert.IsTrue(query.Where(row => string.Compare(row.Name, "value", StringComparison.CurrentCulture) > 0).IsError, "Compare CurrentCulture");
        Assert.IsTrue(query.Where(row => row.Name.Equals("value", StringComparison.CurrentCultureIgnoreCase)).IsError, "Equals CurrentCultureIgnoreCase");
        Assert.IsTrue(query.Where(row => row.Name.StartsWith("value", StringComparison.CurrentCultureIgnoreCase)).IsError, "StartsWith CurrentCultureIgnoreCase");
        Assert.IsTrue(query.Where(row => row.Name.Contains("value", StringComparison.CurrentCultureIgnoreCase)).IsError, "Contains CurrentCultureIgnoreCase");
        Assert.IsTrue(query.Where(row => string.Compare(row.Name, "value", StringComparison.CurrentCultureIgnoreCase) > 0).IsError, "Compare CurrentCultureIgnoreCase");
        Assert.IsTrue(query.Where(row => row.Name.Equals("value", StringComparison.InvariantCulture)).IsError, "Equals InvariantCulture");
        Assert.IsTrue(query.Where(row => row.Name.StartsWith("value", StringComparison.InvariantCulture)).IsError, "StartsWith InvariantCulture");
        Assert.IsTrue(query.Where(row => row.Name.Contains("value", StringComparison.InvariantCulture)).IsError, "Contains InvariantCulture");
        Assert.IsTrue(query.Where(row => string.Compare(row.Name, "value", StringComparison.InvariantCulture) > 0).IsError, "Compare InvariantCulture");
        Assert.IsTrue(query.Where(row => row.Name.Equals("value", StringComparison.InvariantCultureIgnoreCase)).IsError, "Equals InvariantCultureIgnoreCase");
        Assert.IsTrue(query.Where(row => row.Name.StartsWith("value", StringComparison.InvariantCultureIgnoreCase)).IsError, "StartsWith InvariantCultureIgnoreCase");
        Assert.IsTrue(query.Where(row => row.Name.Contains("value", StringComparison.InvariantCultureIgnoreCase)).IsError, "Contains InvariantCultureIgnoreCase");
        Assert.IsTrue(query.Where(row => string.Compare(row.Name, "value", StringComparison.InvariantCultureIgnoreCase) > 0).IsError, "Compare InvariantCultureIgnoreCase");
        Assert.IsFalse(query.Where(row => row.Name.StartsWith("value", StringComparison.Ordinal)).IsError);
        Assert.IsFalse(query.Where(row => row.Name.Contains("value", StringComparison.Ordinal)).IsError);
    }
}
