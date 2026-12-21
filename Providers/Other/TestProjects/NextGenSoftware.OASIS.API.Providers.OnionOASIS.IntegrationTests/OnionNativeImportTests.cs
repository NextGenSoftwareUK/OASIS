using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.ONION_Protocol;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.OnionOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class OnionNativeImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactCallerRecordsThroughTorAndProjectsOnlyTheRequestedValue()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "onion-encrypted-records";
        var endpoint = Require("OASIS_ONION_IMPORT_SERVICE");
        var token = Require("OASIS_ORBITDB_STORAGE_TOKEN");
        var origin = Require("OASIS_ONION_SEED_ORIGIN");
        var key = RandomNumberGenerator.GetBytes(32);
        using var seed = new PrivateKeyValueBackend(new StorageServiceKeyValueBackend(
            origin, token, "owned Onion import fixture", "/orbitdb/"), key, compress: true);

        await seed.PutAsync("sample/a", "first");
        await seed.PutAsync("sample/b", "second");
        await seed.PutAsync("unselected/c", "outside the caller selection");
        var connection = For("sample/b", "sample/a");
        var reader = new OnionNativeKeyValueReader();

        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("sample/a", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("first", first.Result.Records.Single().Fields["value"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("sample/b", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "key", "sample/b", ["value"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        Assert.AreEqual("second", mapped.Result.Single().Fields["value"]);
        Assert.IsFalse(mapped.Result.Single().Fields.ContainsKey("key"));
        var excluded = await reader.QueryNativeRecordsAsync(source, "key", "unselected/c", ["value"], 1, connection);
        Assert.IsFalse(excluded.IsError, excluded.Message);
        Assert.AreEqual(0, excluded.Result.Count);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1,
            For("sample/a", "unselected/c"))).IsError);
        connection["encryptionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, connection)).IsError);

        NativeConnection For(params string[] keys) => new()
        {
            ["serviceUrl"] = endpoint,
            ["serviceToken"] = token,
            ["encryptionKey"] = Convert.ToBase64String(key),
            ["keys"] = JsonSerializer.Serialize(keys)
        };
    }

    private static string Require(string name) => Environment.GetEnvironmentVariable(name)
        ?? throw new InvalidOperationException(name + " is required for the owned Tor fixture.");
}
