using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.OrbitDBOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class OrbitDbNativeKeyValueImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsRetainedOrbitDbPrefixAndProjectsExactStringValue()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_ORBITDB_URL");
        var token = Environment.GetEnvironmentVariable("OASIS_TRACK4_ORBITDB_TOKEN");
        var address = Environment.GetEnvironmentVariable("OASIS_TRACK4_ORBITDB_ADDRESS");
        Assert.IsFalse(string.IsNullOrWhiteSpace(endpoint));
        Assert.IsFalse(string.IsNullOrWhiteSpace(token));
        Assert.IsFalse(string.IsNullOrWhiteSpace(address));
        var original = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            NativeConnectionGuard.AllowPrivateOverride = true;
            var caller = new NativeConnection
            {
                ["serviceUrl"] = endpoint!,
                ["serviceToken"] = token!,
                ["address"] = address!,
                ["prefix"] = "scope/"
            };
            var reader = new OrbitDbNativeKeyValueReader();
            var sources = await reader.ListNativeDataSourcesAsync(caller);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(address, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(address!, null, 1, caller);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("scope/a", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(address!, first.Result.ContinuationToken, 1, caller);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("scope/b", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var mapped = await reader.QueryNativeRecordsAsync(address!, "OrbitDbKey", "scope/b",
                ["OrbitDbValue"], 1, caller);
            Assert.IsFalse(mapped.IsError, mapped.Message);
            var found = mapped.Result.Single();
            Assert.AreEqual("scope/b", found.NativeKey);
            Assert.AreEqual("bravo ☄", found.Fields["OrbitDbValue"]);
            Assert.IsFalse(found.Fields.ContainsKey("OrbitDbKey"));

            var otherPrefix = new NativeConnection(caller) { ["prefix"] = "outside/" };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(address!, first.Result.ContinuationToken, 1, otherPrefix)).IsError);
            var foreign = new NativeConnection(caller) { ["address"] = address + "Z" };
            Assert.IsTrue((await reader.ListNativeDataSourcesAsync(foreign)).IsError);
            var unauthorized = new NativeConnection(caller) { ["serviceToken"] = "F" + token };
            Assert.IsTrue((await reader.ListNativeDataSourcesAsync(unauthorized)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = original;
        }
    }
}
