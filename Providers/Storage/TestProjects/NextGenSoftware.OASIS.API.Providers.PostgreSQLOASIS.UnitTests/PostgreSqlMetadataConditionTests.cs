using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.UnitTests;

[TestClass]
public class PostgreSqlMetadataConditionTests
{
    [DataTestMethod]
    [DataRow(MetaKeyValuePairMatchMode.All, " AND ")]
    [DataRow(MetaKeyValuePairMatchMode.Any, " OR ")]
    public void KeysAndValuesAreBoundAsParameters(MetaKeyValuePairMatchMode mode, string joiner)
    {
        var (condition, parameters) = PostgreSQLOASIS.MetadataCondition(
            new Dictionary<string, string> { ["k'; DROP TABLE x;--"] = "v'1", ["second"] = "v2" }, mode);

        Assert.IsFalse(condition.Contains("DROP TABLE"));
        Assert.IsFalse(condition.Contains("v'1"));
        StringAssert.Contains(condition, joiner);
        StringAssert.Contains(condition, "->@key0");
        StringAssert.Contains(condition, "=@value1");
        Assert.AreEqual(4, parameters.Count);
        Assert.AreEqual("k'; DROP TABLE x;--", parameters[0].Value);
        Assert.AreEqual("v'1", parameters[1].Value);
    }

    [DataTestMethod]
    [DataRow(MetaKeyValuePairMatchMode.All, 2)]
    [DataRow(MetaKeyValuePairMatchMode.Any, 1)]
    public void IndexedConditionBindsParametersAndUsesTheIndexExpression(MetaKeyValuePairMatchMode mode, int overlaps)
    {
        var (condition, parameters) = PostgreSQLOASIS.MetadataTokenCondition(
            new Dictionary<string, string> { ["k'; DROP TABLE x;--"] = "v'1", ["second"] = "v2" }, mode);

        Assert.IsFalse(condition.Contains("DROP TABLE"));
        Assert.IsFalse(condition.Contains("v'1"));
        Assert.AreEqual(overlaps, condition.Split("&&").Length - 1);
        StringAssert.Contains(condition, "oasis_metadata_tokens_v1(data_json) @> ARRAY['*']");
        Assert.AreEqual(4, parameters.Count);
    }
}
