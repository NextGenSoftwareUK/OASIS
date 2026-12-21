using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.AppwriteOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class AppwriteNativeDataTests
{
    [TestMethod]
    public async Task ImportsNativeDocumentIdsAndProjectsTypedApplicationFields()
    {
        string Require(string variable) => Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException("Missing disposable Appwrite fixture setting " + variable);
        var endpoint = Require("OASIS_APPWRITE_ENDPOINT").TrimEnd('/');
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var service) &&
            service.IsLoopback && service.Scheme == "http", "Self-hosted loopback Appwrite is required.");
        var project = Require("OASIS_APPWRITE_PROJECT");
        var key = Require("OASIS_APPWRITE_KEY");
        var database = Require("OASIS_APPWRITE_DATABASE");
        var collection = "app" + Guid.NewGuid().ToString("N");
        var path = $"databases/{database}/collections/{collection}";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(75));
        using var direct = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = new Uri(endpoint + "/")
        };
        direct.DefaultRequestHeaders.Add("X-Appwrite-Project", project);
        direct.DefaultRequestHeaders.Add("X-Appwrite-Key", key);
        await CreateAsync(direct, $"databases/{database}/collections",
            new { collectionId = collection, name = collection, documentSecurity = false }, deadline.Token);
        await CreateAsync(direct, path + "/attributes/string",
            new { key = "label", size = 120, required = true }, deadline.Token);
        await CreateAsync(direct, path + "/attributes/integer",
            new { key = "score", required = true }, deadline.Token);
        while (true)
        {
            var attributes = await direct.GetStringAsync(path + "/attributes", deadline.Token);
            using var status = JsonDocument.Parse(attributes);
            var states = status.RootElement.GetProperty("attributes").EnumerateArray()
                .Select(attribute => attribute.GetProperty("status").GetString()).ToArray();
            Assert.IsFalse(states.Any(state => state is "failed" or "stuck"));
            if (states.Count(state => state == "available") == 2)
                break;
            await Task.Delay(500, deadline.Token);
        }

        await CreateAsync(direct, path + "/documents",
            new { documentId = "omega", data = new { label = "application-omega", score = 9 } }, deadline.Token);
        await CreateAsync(direct, path + "/documents",
            new { documentId = "alpha", data = new { label = "application-alpha", score = 7 } }, deadline.Token);
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new AppwriteNativeDataReader();
            var connection = new NativeConnection
            {
                ["endpoint"] = endpoint,
                ["projectId"] = project,
                ["apiKey"] = key,
                ["databaseId"] = database,
                ["collectionId"] = collection
            };
            var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(collection, sources.Result.Single().Name);
            var first = await reader.ReadNativeRecordsAsync(collection, null, 1, connection, deadline.Token);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.AreEqual("alpha", first.Result.Records.Single().NativeKey);
            Assert.AreEqual("alpha", first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(collection, first.Result.ContinuationToken, 1, connection, deadline.Token);
            Assert.IsFalse(second.IsError, second.Message);
            Assert.AreEqual("omega", second.Result.Records.Single().NativeKey);
            Assert.IsNull(second.Result.ContinuationToken);
            var selected = await reader.QueryNativeRecordsAsync(
                collection, "score", 9L, ["label"], 1, connection, deadline.Token);
            Assert.IsFalse(selected.IsError, selected.Message);
            Assert.AreEqual("omega", selected.Result.Single().NativeKey);
            Assert.AreEqual("application-omega", selected.Result.Single().Fields["label"]);

            using var stored = JsonDocument.Parse(await direct.GetStringAsync(path + "/documents/omega", deadline.Token));
            Assert.AreEqual(9, stored.RootElement.GetProperty("score").GetInt32());
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }

    private static async Task CreateAsync(HttpClient direct, string path, object payload, CancellationToken token)
    {
        using var response = await direct.PostAsJsonAsync(path, payload, token);
        Assert.IsTrue(response.IsSuccessStatusCode,
            $"Appwrite fixture creation failed at {path}, HTTP {(int)response.StatusCode}.");
    }
}
