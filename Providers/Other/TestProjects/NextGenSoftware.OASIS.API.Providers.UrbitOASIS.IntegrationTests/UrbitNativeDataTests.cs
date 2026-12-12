using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.UrbitOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class UrbitNativeDataTests
{
    [TestMethod]
    public async Task ImportsOwnedScryRowsAndVirtuallyProjectsTheirNativeValues()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_URBIT_URL");
        var code = Environment.GetEnvironmentVariable("OASIS_URBIT_CODE");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var ship) && ship.IsLoopback,
            "A disposable loopback Urbit ship is required.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(code), "The disposable ship's login code is required.");
        var store = new UrbitKeyValueBackend(endpoint!, code);
        var key = "track4-native/" + Guid.NewGuid().ToString("N");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        const string data = """[{"id":"omega","score":9,"label":"original-omega"},{"id":"alpha","score":7,"label":"original-alpha"}]""";
        await store.PutAsync(key, data, deadline.Token);
        var prior = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new UrbitNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = ship!.AbsoluteUri,
                ["loginCode"] = code!,
                ["scryPath"] = "/~/scry/oasis-kv/entry/" + UrbitKeyValueBackend.Hex(key) + ".json",
                ["keyField"] = "id"
            };
            const string source = "scry-records";
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(source, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("alpha", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("omega", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);
            var projected = await reader.QueryNativeRecordsAsync(source, "score", 9L, ["label"], 1, connection, deadline.Token);
            Assert.IsFalse(projected.IsError, projected.Message);
            Assert.AreEqual("omega", projected.Result.Single().NativeKey);
            Assert.AreEqual("original-omega", projected.Result.Single().Fields["label"]);
            Assert.AreEqual(data, await store.GetAsync(key, deadline.Token));
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = prior;
            using var clean = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await store.DeleteAsync(key, clean.Token);
        }
    }
}
