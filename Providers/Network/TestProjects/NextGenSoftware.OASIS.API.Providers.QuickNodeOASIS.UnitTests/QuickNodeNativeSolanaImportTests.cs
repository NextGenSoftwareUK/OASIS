using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS.UnitTests;

[TestClass]
public sealed class QuickNodeNativeSolanaImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsFinalizedSolanaMetadataAndProjectsTheExactAccount()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "quicknode-solana-finalized-accounts";
        const string system = "11111111111111111111111111111111";
        const string token = "TokenkegQfeZyiNwAJbNbGKPFXCWuBvf9Ss623VQ5DA";
        const string rent = "SysvarRent111111111111111111111111111111111";
        var reader = new QuickNodeNativeSolanaReader();
        var connection = For(token, rent, system);
        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        var systemRow = first.Result.Records.Single();
        Assert.AreEqual(system, systemRow.NativeKey);
        Assert.AreEqual("NativeLoader1111111111111111111111111111111", systemRow.Fields["SolanaAccountOwner"]);
        Assert.AreEqual(true, systemRow.Fields["SolanaExecutable"]);
        Assert.IsFalse(systemRow.Fields.ContainsKey("data"));

        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 5, connection);
        Assert.IsFalse(second.IsError, second.Message);
        CollectionAssert.AreEqual(new[] { rent, token }, second.Result.Records.Select(row => row.NativeKey).ToArray());
        Assert.IsNull(second.Result.ContinuationToken);

        var queried = await reader.QueryNativeRecordsAsync(source, "SolanaAccountAddress", rent,
            ["SolanaAccountOwner", "SolanaExecutable"], 1, connection);
        Assert.IsFalse(queried.IsError, queried.Message);
        var mapped = queried.Result.Single();
        Assert.AreEqual(rent, mapped.NativeKey);
        Assert.AreEqual("Sysvar1111111111111111111111111111111111111", mapped.Fields["SolanaAccountOwner"]);
        Assert.AreEqual(false, mapped.Fields["SolanaExecutable"]);
        Assert.IsFalse(mapped.Fields.ContainsKey("SolanaAccountAddress"));

        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            For(system, token))).IsError);
        Assert.IsTrue((await reader.ListNativeDataSourcesAsync(For(system, system))).IsError);
    }

    private static NativeConnection For(params string[] addresses) => new() { ["addresses"] = string.Join(",", addresses) };
}
