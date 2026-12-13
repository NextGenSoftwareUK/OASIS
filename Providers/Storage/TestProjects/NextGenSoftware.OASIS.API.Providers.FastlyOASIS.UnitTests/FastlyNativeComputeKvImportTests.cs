using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.FastlyOASIS.UnitTests;

[TestClass, DoNotParallelize]
public sealed class FastlyNativeComputeKvImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsOwnedComputeKvStringsAndProjectsExactValues()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_FASTLY_URL");
        var token = Environment.GetEnvironmentVariable("OASIS_FASTLY_SERVICE_TOKEN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(endpoint));
        Assert.IsFalse(string.IsNullOrWhiteSpace(token));
        var original = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            NativeConnectionGuard.AllowPrivateOverride = true;
            var connection = new NativeConnection
            {
                ["serviceUrl"] = endpoint!,
                ["serviceToken"] = token!,
                ["keys"] = JsonSerializer.Serialize(new[] { "import/b", "import/a" })
            };
            var reader = new FastlyNativeComputeKvReader();
            var discovered = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(discovered.IsError, discovered.Message);
            var source = discovered.Result.Single().Name;
            Assert.IsTrue(source.StartsWith("fastly-compute-kv/", StringComparison.Ordinal));

            var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("import/a", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("import/b", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);

            var projected = await reader.QueryNativeRecordsAsync(source, "FastlyKey", "import/b", ["FastlyValue"], 1, connection);
            Assert.IsFalse(projected.IsError, projected.Message);
            Assert.AreEqual("bravo ☄", projected.Result.Single().Fields["FastlyValue"]);
            Assert.IsFalse(projected.Result.Single().Fields.ContainsKey("FastlyKey"));
            var absent = new NativeConnection(connection) { ["keys"] = JsonSerializer.Serialize(new[] { "import/missing" }) };
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, absent)).IsError);
            Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, absent)).IsError);
            var unauthorized = new NativeConnection(connection) { ["serviceToken"] = "X" + token };
            Assert.IsTrue((await reader.ListNativeDataSourcesAsync(unauthorized)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = original;
        }
    }
}
