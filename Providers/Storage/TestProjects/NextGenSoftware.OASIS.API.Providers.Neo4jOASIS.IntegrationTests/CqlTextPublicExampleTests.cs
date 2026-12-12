extern alias ShippingWeb4;

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CqlTextCompiler = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlTextCompiler;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

[TestClass]
public sealed class CqlTextPublicExampleTests
{
    private const string Provider = "TRONOASIS";
    private const string Prefix = "SELECT * FROM TRONOASIS WHERE metadata.TronBlockHeight ";
    private const string Reviewed = Prefix + "IN ('1', '2') LIMIT 3 TIMEOUT 200";
    private readonly CqlTextCompiler compiler = new();

    [DataTestMethod]
    [DataRow(Prefix + "IN ('2', '1') LIMIT 2 TIMEOUT 200", true)]
    [DataRow(Prefix + "IN ('1', '3') LIMIT 2 TIMEOUT 200", false)]
    [DataRow(Prefix + "IN ('1', '2') LIMIT 1 TIMEOUT 200", false)]
    [DataRow(Prefix + "IN ('1', '2') LIMIT 3 TIMEOUT 201", false)]
    [DataRow(Prefix + "IN ('1', '2') LIMIT 2 OFFSET 1 TIMEOUT 200", false)]
    [DataRow("SELECT * FROM MongoDBOASIS LIMIT 2", false)]
    public void PublicExamplePreservesTheReviewedScope(string draft, bool accepted)
    {
        var example = compiler.Compile(Reviewed);
        var catalogue = JsonSerializer.Serialize(new[] { new
        {
            provider = Provider,
            available = true,
            examples = new[] { new { id = "public-records", operation = "Rows", available = true, request = example.Body } }
        } });
        Assert.AreEqual(accepted, compiler.MatchesPublicExample(compiler.Compile(draft), catalogue, Provider));
    }
}
