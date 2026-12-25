using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS.UnitTests;

[TestClass]
public class ArcadeDbCqlMetadataTests
{
    [TestMethod]
    public void ContentFieldsKeepOneNamePerMetadataTypeAndLeaveOutWhatNoComparisonCanMatch()
    {
        var fields = ArcadeDbCqlCompiler.ContentFields(
            "{\"Name\":\"x\",\"MetaData\":{\"a\":\"xy\",\"n\":5,\"d\":1.5,\"b\":false,\"o\":{\"k\":2},\"l\":[1],\"z\":null}}");
        var metadata = (Dictionary<string, object>)fields["cqlMeta"]!;
        CollectionAssert.AreEquivalent(new[] { "s_61", "n_6E", "b_62", "n_6F_6B" }, metadata.Keys.ToArray());
        Assert.AreEqual("xy", metadata["s_61"]); Assert.AreEqual(5L, metadata["n_6E"]); Assert.AreEqual(false, metadata["b_62"]);
        Assert.AreEqual(ArcadeDbCqlCompiler.ContentVersion, fields["cqlVersion"]);
    }
}
