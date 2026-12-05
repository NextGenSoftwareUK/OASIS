using System.Net;
using System.Net.Http.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.DaprOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class DaprNativeDataTests
{
    [TestMethod]
    public async Task ImportsOwnedSidecarStateAndVirtuallyProjectsTypedProperties()
    {
        var origin = Environment.GetEnvironmentVariable("OASIS_TRACK4_DAPR_ORIGIN");
        Assert.IsTrue(Uri.TryCreate(origin, UriKind.Absolute, out var fixture)
            && fixture.IsLoopback && fixture.Scheme == "http", "A disposable Dapr sidecar is required.");
        var token = Environment.GetEnvironmentVariable("OASIS_TRACK4_DAPR_TOKEN");
        Assert.IsFalse(string.IsNullOrWhiteSpace(token), "The disposable sidecar token is required.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var direct = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = fixture
        };
        direct.DefaultRequestHeaders.Add("dapr-api-token", token);
        var prefix = Guid.NewGuid().ToString("N");
        var alpha = prefix + ":alpha";
        var omega = prefix + ":omega";
        var missing = prefix + ":missing";
        using var seed = await direct.PostAsJsonAsync("v1.0/state/oasis-async", new[]
        {
            new { key = alpha, value = new { label = "alpha", score = 7 } },
            new { key = omega, value = new { label = "omega", score = 9 } }
        }, deadline.Token);
        Assert.AreEqual(HttpStatusCode.NoContent, seed.StatusCode);

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new DaprNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = origin!,
                ["apiToken"] = token!,
                ["storeName"] = "oasis-async",
                ["keys"] = string.Join(',', omega, missing, alpha)
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("oasis-async", sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync("oasis-async", null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual(alpha, first.Result.Records.Single().NativeKey);
            Assert.AreEqual(7L, first.Result.Records.Single().Fields["score"]);
            var next = await reader.ReadNativeRecordsAsync("oasis-async", first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual(omega, next.Result.Records.Single().NativeKey);
            Assert.IsNull(next.Result.ContinuationToken);

            var query = await reader.QueryNativeRecordsAsync("oasis-async", "score", 9L, ["label"], 2, connection, deadline.Token);
            Assert.IsFalse(query.IsError, query.Message);
            Assert.AreEqual(omega, query.Result.Single().NativeKey);
            Assert.AreEqual("omega", query.Result.Single().Fields["label"]);
            var denied = await reader.ListNativeDataSourcesAsync(
                new NativeConnection(connection) { ["apiToken"] = "fixture-token-invalid" }, deadline.Token);
            Assert.IsTrue(denied.IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
