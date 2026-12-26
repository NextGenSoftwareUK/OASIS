using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Infrastructure.Services.Aztec;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.UnitTests;

/// <summary>
/// Each value given to aztec-wallet reaches it as exactly one argument. The CLI here is a local node script that records
/// the arguments it received; no Aztec node or wallet is involved.
/// </summary>
[TestClass][DoNotParallelize]
public sealed class AztecCliArgumentTests
{
    [TestMethod]
    public async Task AnAddressContainingOptionTextReachesTheCliAsOneArgument()
    {
        var argvFile = Path.Combine(Path.GetTempPath(), $"oasis-aztec-argv-{Guid.NewGuid():N}.json");
        var previous = Environment.GetEnvironmentVariable("OASIS_AZTEC_ARGV_FILE");
        try
        {
            Environment.SetEnvironmentVariable("OASIS_AZTEC_ARGV_FILE", argvFile);
            var cli = new AztecCLIService(nodeUrl: "http://127.0.0.1:1/configured-node", aztecCliPath: "node", nodeJsServiceUrl: "")
            {
                CliPrefixArguments = new[] { Path.Combine(AppContext.BaseDirectory, "Fixtures", "aztec-cli-argv.mjs") }
            };

            var sent = await cli.SendTransactionAsync("alice", "0xabc --node-url http://x", "transfer", new object[] { "1 --from accounts:bob" });

            Assert.IsFalse(sent.IsError, sent.Message);
            var argv = JsonSerializer.Deserialize<string[]>(File.ReadAllText(argvFile))!;
            CollectionAssert.AreEqual(new[]
            {
                "send", "transfer", "--node-url", "http://127.0.0.1:1/configured-node", "--from", "accounts:alice",
                "--payment", "method=fpc-sponsored,fpc=contracts:sponsoredfpc", "--contract-address", "0xabc --node-url http://x",
                "--args", "1 --from accounts:bob"
            }, argv);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OASIS_AZTEC_ARGV_FILE", previous);
            File.Delete(argvFile);
        }
    }

    [TestMethod]
    public void TheStartInfoCarriesNoCommandLineString()
    {
        var cli = new AztecCLIService(nodeUrl: "http://127.0.0.1:1", aztecCliPath: "aztec-wallet", nodeJsServiceUrl: "");

        var start = cli.CreateStartInfo(new[] { "create-account", "--alias", "a b --secret-key c" });

        Assert.AreEqual(string.Empty, start.Arguments);
        CollectionAssert.AreEqual(new[] { "create-account", "--alias", "a b --secret-key c" }, start.ArgumentList.ToArray());
    }
}
