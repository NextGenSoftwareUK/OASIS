using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.UnitTests;

[TestClass]
[DoNotParallelize]
public sealed class SolanaAgaveNativeImportTests
{
    [TestMethod, TestCategory("NativeEngineFixture"), TestCategory("RequiresSetting")]
    public async Task ReadsFinalizedSystemAccountsAndProjectsOneExactBalance()
    {
        const string rpc = "https://127.0.0.1:18932";
        const string program = "11111111111111111111111111111111";
        Assert.AreEqual("1", Environment.GetEnvironmentVariable("OASIS_SOLANA_AGAVE_IMPORT"),
            "Run against the owned Agave fixture supplied by the qualification workflow.");
        Assert.AreEqual(rpc, Environment.GetEnvironmentVariable("OASIS_SOLANA_AGAVE_RPC"));
        var firstAddress = FixtureAddress("OASIS_SOLANA_FIRST_ADDRESS");
        var secondAddress = FixtureAddress("OASIS_SOLANA_SECOND_ADDRESS");
        Assert.AreNotEqual(firstAddress, secondAddress);

        var identity = new Account();
        var reader = new SolanaOASIS(rpc, identity.PrivateKey.Key, identity.PublicKey.Key);
        var settings = new NativeConnection { ["rpcUrl"] = rpc, ["programs"] = program };
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var sources = await reader.ListNativeDataSourcesAsync(settings);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(program, sources.Result.Single().Name);
            Assert.IsTrue(sources.Result.Single().EstimatedRecordCount >= 2);

            var first = await reader.ReadNativeRecordsAsync(program, null, 1, settings);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(1, first.Result.Records.Count);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var rest = await reader.ReadNativeRecordsAsync(program, first.Result.ContinuationToken, 1000, settings);
            Assert.IsFalse(rest.IsError, rest.Message);
            Assert.IsNull(rest.Result.ContinuationToken);

            var records = first.Result.Records.Concat(rest.Result.Records).ToDictionary(item => item.NativeKey);
            Assert.AreEqual(123456789L, records[firstAddress].Fields["lamports"]);
            Assert.AreEqual(246813579L, records[secondAddress].Fields["lamports"]);
            Assert.AreEqual(program, records[firstAddress].Fields["owner"]);
            var mapped = await reader.QueryNativeRecordsAsync(program, "lamports", 246813579L,
                ["owner", "executable", "dataLength"], 1, settings);
            Assert.IsFalse(mapped.IsError, mapped.Message);
            var record = mapped.Result.Single();
            Assert.AreEqual(secondAddress, record.NativeKey);
            Assert.AreEqual(program, record.Fields["owner"]);
            Assert.AreEqual(false, record.Fields["executable"]);
            Assert.AreEqual(0L, record.Fields["dataLength"]);
            Assert.AreEqual(3, record.Fields.Count);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static string FixtureAddress(string name)
    {
        var address = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(address), $"The Agave fixture must supply {name}.");
        return address!;
    }
}
