using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

[TestClass]
public sealed class ZkSyncSsoNativeValidatorImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsFinalizedOfficialValidatorsFromTheOwnedZkSyncOsFixture()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var input = Environment.GetEnvironmentVariable("ZKSYNC_SSO_TEST_CONNECTION");
        Assert.IsFalse(string.IsNullOrWhiteSpace(input), "The owned ZKsync OS fixture is required.");
        var connection = JsonSerializer.Deserialize<NativeConnection>(input!)!;
        using var expected = JsonDocument.Parse(connection["modules"]);
        var approved = expected.RootElement.EnumerateArray()
            .ToDictionary(value => value.GetProperty("address").GetString()!,
                value => value.GetProperty("runtimeSha256").GetString()!, StringComparer.Ordinal);
        Assert.AreEqual(3, approved.Count);
        var addresses = approved.Keys.Order(StringComparer.Ordinal).ToArray();

        const string source = "zksync-sso-finalized-validators";
        var saved = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new ZkSyncSsoNativeValidatorReader();
            var listed = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(listed.IsError, listed.Message);
            Assert.AreEqual(source, listed.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            var row = first.Result.Records.Single();
            Assert.AreEqual(addresses[0], row.NativeKey);
            Assert.AreEqual(approved[row.NativeKey], row.Fields["ZkSyncSsoBytecodeSha256"]);
            Assert.AreEqual("validator", row.Fields["ZkSyncSsoModuleType"]);
            Assert.IsNotNull(first.Result.ContinuationToken);

            var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 8, connection);
            Assert.IsFalse(next.IsError, next.Message);
            CollectionAssert.AreEqual(addresses.Skip(1).ToArray(), next.Result.Records.Select(r => r.NativeKey).ToArray());

            var mapped = await reader.QueryNativeRecordsAsync(source, "ZkSyncSsoContractAddress", addresses[1],
                ["ZkSyncSsoBytecodeSha256", "ZkSyncSsoChainId"], 1, connection);
            Assert.IsFalse(mapped.IsError, mapped.Message);
            var validated = mapped.Result.Single();
            Assert.AreEqual(approved[addresses[1]], validated.Fields["ZkSyncSsoBytecodeSha256"]);
            Assert.AreEqual(6565L, validated.Fields["ZkSyncSsoChainId"]);
            Assert.IsFalse(validated.Fields.ContainsKey("ZkSyncSsoContractAddress"));

            connection["modules"] = JsonSerializer.Serialize(new[] {
                new { address = addresses[0], runtimeSha256 = new string('0', 64) }
            });
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection)).IsError);
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, connection)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = saved;
        }
    }
}
