using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

[TestClass]
public sealed class CqlMetadataScalarsTests
{
    private const string Record = "{\"MetaData\":{\"a\":\"xy\",\"n\":5,\"d\":1.5,\"b\":false,\"o\":{\"k\":2},\"l\":[1],\"z\":null}}";

    [TestMethod]
    public void NestedEntriesKeepTypesApartAndLeaveOutWhatNoComparisonCanMatch()
    {
        var entries = CqlNestedMetadata.Entries(Record).Select(entry => entry!.ToJsonString()).ToArray();
        CollectionAssert.AreEquivalent(new[] { "{\"k\":\"61\",\"s\":\"xy\"}", "{\"k\":\"6E\",\"n\":5}",
            "{\"k\":\"62\",\"b\":false}", "{\"k\":\"6F_6B\",\"n\":2}" }, entries);
        Assert.IsTrue(CqlNestedMetadata.ExceedsIndexedText(Record, 1));
        Assert.IsFalse(CqlNestedMetadata.ExceedsIndexedText(Record, 2));
        Assert.AreEqual(0, CqlNestedMetadata.Entries("{}").Count);
    }
}
