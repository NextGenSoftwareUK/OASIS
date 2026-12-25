using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS.UnitTests;

[TestClass]
public class RavenDbCqlMetadataTests
{
    [TestMethod]
    public void MetadataFieldsKeepOneNamePerTypeAndLeaveOutWhatNoComparisonCanMatch()
    {
        var fields = RavenDbCqlCompiler.MetadataFields(
            "{\"MetaData\":{\"a\":\"xy\",\"n\":5,\"d\":1.5,\"b\":false,\"o\":{\"k\":2},\"l\":[1],\"z\":null}}");
        CollectionAssert.AreEquivalent(new[] { "s_61", "n_6E", "b_62", "n_6F_6B" }, fields.Keys.ToArray());
        Assert.AreEqual(0, RavenDbCqlCompiler.MetadataFields("{}").Count);
    }
}
