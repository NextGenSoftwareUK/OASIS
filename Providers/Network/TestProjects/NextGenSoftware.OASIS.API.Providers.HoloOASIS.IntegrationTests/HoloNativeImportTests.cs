using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.IntegrationTests;

public sealed class HoloNativeImportTests
{
    [Fact]
    public async Task ReadsExactPublicHolonsWithAnOwnedAppAndReadOnlyZomeGrant()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var path = Environment.GetEnvironmentVariable("OASIS_HOLOCHAIN_IMPORT_RECEIPT");
        Assert.False(string.IsNullOrWhiteSpace(path));
        using var receipt = JsonDocument.Parse(await File.ReadAllTextAsync(path!));
        var config = receipt.RootElement.GetProperty("configuration");
        var ids = receipt.RootElement.GetProperty("ids").EnumerateArray().Select(x => x.GetGuid()).ToArray();
        Assert.Equal(3, ids.Length);
        var keys = ids.Order().ToArray();
        var origin = $"ws://127.0.0.1:{receipt.RootElement.GetProperty("appPort").GetInt32()}/";
        var previousOrigin = Environment.GetEnvironmentVariable("OASIS_HOLOCHAIN_IMPORT_ORIGIN");
        var previousPrivate = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            Environment.SetEnvironmentVariable("OASIS_HOLOCHAIN_IMPORT_ORIGIN", origin);
            NativeConnectionGuard.AllowPrivateOverride = true;
            const string source = "holochain-public-holons";
            var reader = new HolochainNativeHolonReader();
            var connection = For(ids);
            var listed = await reader.ListNativeDataSourcesAsync(connection);
            Assert.False(listed.IsError, listed.Message);
            Assert.Equal(source, Assert.Single(listed.Result).Name);

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
            Assert.False(first.IsError, first.Message);
            Assert.Equal(keys[0].ToString("D"), Assert.Single(first.Result.Records).NativeKey);
            Assert.NotNull(first.Result.ContinuationToken);
            var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 3, connection);
            Assert.False(rest.IsError, rest.Message);
            Assert.Equal(keys.Skip(1).Select(id => id.ToString("D")), rest.Result.Records.Select(row => row.NativeKey));
            Assert.Null(rest.Result.ContinuationToken);

            var request = ids[1].ToString("D");
            var mapped = await reader.QueryNativeRecordsAsync(source, "HolochainHolonId", request, ["name"], 1, connection);
            Assert.False(mapped.IsError, mapped.Message);
            var row = Assert.Single(mapped.Result);
            Assert.Equal(request, row.NativeKey);
            Assert.Equal("Owned Holochain record 2", row.Fields["name"]);
            Assert.False(row.Fields.ContainsKey("HolochainHolonId"));

            var missing = await reader.ReadNativeRecordsAsync(source, null, 1, For([Guid.NewGuid()]));
            Assert.True(missing.IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previousPrivate;
            Environment.SetEnvironmentVariable("OASIS_HOLOCHAIN_IMPORT_ORIGIN", previousOrigin);
        }

        NativeConnection For(Guid[] selected) => new()
        {
            ["appId"] = Value("InstalledAppId"),
            ["keys"] = string.Join(",", selected.Select(id => id.ToString("D"))),
            ["dnaHash"] = Value("DnaHash"),
            ["agentKey"] = Value("AgentKey"),
            ["appToken"] = Value("AppToken"),
            ["capabilitySecret"] = Value("CapabilitySecret"),
            ["signingKey"] = Value("SigningKey"),
            ["signingPrivateKey"] = Value("SigningPrivateKey")
        };
        string Value(string field) => config.GetProperty(field).GetString()!;
    }
}
