using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Provider = global::NextGenSoftware.OASIS.API.Providers.DatabricksOASIS.DatabricksOASIS;

namespace NextGenSoftware.OASIS.API.Providers.DatabricksOASIS.UnitTests;

/// <summary>A statement that failed or has not finished must not read as an empty result.</summary>
[TestClass]
public class StatementStateTests
{
    [DataTestMethod]
    [DataRow("""{"status":{"state":"FAILED","error":{"message":"table not found"}}}""")]
    [DataRow("""{"status":{"state":"PENDING"}}""")]
    public void AStatementThatDidNotSucceedThrows(string response)
    {
        using var document = JsonDocument.Parse(response);
        Assert.ThrowsException<InvalidOperationException>(() => Provider.EnsureStatementSucceeded(document.RootElement));
    }

    [TestMethod]
    public void ASucceededStatementPasses()
    {
        using var document = JsonDocument.Parse("""{"status":{"state":"SUCCEEDED"}}""");
        Provider.EnsureStatementSucceeded(document.RootElement);
    }
}
