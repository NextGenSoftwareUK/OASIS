using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.DruidOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class DruidNativeDataTests
{
    [TestMethod]
    public async Task ImportsStableApplicationKeysAndProjectsNumericFieldsThroughDruid()
    {
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_DRUID");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var router)
            && router.IsLoopback && router.Scheme == "http", "A disposable Druid Router is required.");

        var name = "track4_app_" + Guid.NewGuid().ToString("N");
        using var lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = router
        };
        await SeedAsync(client, name, lifetime.Token);
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new DruidNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = endpoint!,
                ["datasource"] = name,
                ["keyColumn"] = "application_id",
                ["startUtc"] = "2026-12-01T00:00:00Z",
                ["endUtc"] = "2026-12-02T00:00:00Z"
            };

            var sources = await reader.ListNativeDataSourcesAsync(connection, lifetime.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(name, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(name, null, 1, connection, lifetime.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("alpha", first.Result.Records.Single().NativeKey);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var next = await reader.ReadNativeRecordsAsync(name, first.Result.ContinuationToken, 1, connection, lifetime.Token);
            Assert.IsFalse(next.IsError, next.Message);
            Assert.AreEqual("omega", next.Result.Records.Single().NativeKey);
            Assert.IsNull(next.Result.ContinuationToken);

            var virtualRows = await reader.QueryNativeRecordsAsync(name, "score", 9L, ["application_id", "label"], 1, connection, lifetime.Token);
            Assert.IsFalse(virtualRows.IsError, virtualRows.Message);
            Assert.AreEqual("omega", virtualRows.Result.Single().NativeKey);
            Assert.AreEqual("original-omega", virtualRows.Result.Single().Fields["label"]);
            var duplicate = new NativeConnection(connection)
            {
                ["startUtc"] = "2026-12-02T00:00:00Z",
                ["endUtc"] = "2026-12-03T00:00:00Z"
            };
            var refused = await reader.ReadNativeRecordsAsync(name, null, 1, duplicate, lifetime.Token);
            Assert.IsTrue(refused.IsError, "Duplicate native identities must not silently enter the import.");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static async Task SeedAsync(HttpClient client, string datasource, CancellationToken token)
    {
        const string rows = """
            {"time":"2026-12-01T00:01:00Z","application_id":"omega","label":"original-omega","score":9}
            {"time":"2026-12-01T00:02:00Z","application_id":"alpha","label":"original-alpha","score":7}
            {"time":"2026-12-02T00:01:00Z","application_id":"duplicate","label":"first","score":10}
            {"time":"2026-12-02T00:02:00Z","application_id":"duplicate","label":"second","score":11}
            """;
        var spec = new
        {
            type = "index_parallel",
            spec = new
            {
                dataSchema = new
                {
                    dataSource = datasource,
                    timestampSpec = new { column = "time", format = "iso" },
                    dimensionsSpec = new
                    {
                        dimensions = new object[] { "application_id", "label", new { type = "long", name = "score" } }
                    },
                    granularitySpec = new { segmentGranularity = "day", queryGranularity = "none", rollup = false }
                },
                ioConfig = new
                {
                    type = "index_parallel",
                    inputSource = new { type = "inline", data = rows },
                    inputFormat = new { type = "json" },
                    appendToExisting = true
                },
                tuningConfig = new { type = "index_parallel", maxNumConcurrentSubTasks = 1 }
            }
        };
        using var response = await client.PostAsJsonAsync("druid/indexer/v1/task", spec, token);
        response.EnsureSuccessStatusCode();
        using var receipt = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var task = Uri.EscapeDataString(receipt.RootElement.GetProperty("task").GetString()!);
        while (true)
        {
            using var status = JsonDocument.Parse(await client.GetStringAsync($"druid/indexer/v1/task/{task}/status", token));
            var state = status.RootElement.GetProperty("status").GetProperty("status").GetString();
            Assert.AreNotEqual("FAILED", state, status.RootElement.GetRawText());
            if (state == "SUCCESS")
                break;
            await Task.Delay(500, token);
        }
        while (true)
        {
            using var visible = await client.PostAsJsonAsync("druid/v2/sql",
                new { query = $"SELECT COUNT(*) AS total FROM \"{datasource}\"" }, token);
            if (visible.IsSuccessStatusCode)
            {
                using var result = JsonDocument.Parse(await visible.Content.ReadAsByteArrayAsync(token));
                if (result.RootElement[0].GetProperty("total").GetInt64() == 4)
                    return;
            }
            await Task.Delay(500, token);
        }
    }
}
