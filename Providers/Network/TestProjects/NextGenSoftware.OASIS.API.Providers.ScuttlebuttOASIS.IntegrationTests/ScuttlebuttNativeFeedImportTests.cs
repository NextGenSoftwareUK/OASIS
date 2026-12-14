using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ScuttlebuttOASIS.IntegrationTests;

[Collection("Owned Scuttlebutt feed")]
public sealed class ScuttlebuttNativeFeedImportTests
{
    [Fact, Trait("Category", "RequiresSetting")]
    public async Task ImportsPersistedOwnedFeedRecordsWithAReadOnlyToken()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_TRACK4_SSB_URL");
        var token = Environment.GetEnvironmentVariable("OASIS_TRACK4_SSB_READER_TOKEN");
        var feed = Environment.GetEnvironmentVariable("OASIS_TRACK4_SSB_FEED");
        Assert.False(string.IsNullOrWhiteSpace(endpoint));
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.False(string.IsNullOrWhiteSpace(feed));
        var original = NativeConnectionGuard.AllowPrivateOverride;
        try
        {
            NativeConnectionGuard.AllowPrivateOverride = true;
            var connection = new NativeConnection
            {
                ["serviceUrl"] = endpoint!,
                ["serviceToken"] = token!,
                ["feedId"] = feed!,
                ["keys"] = JsonSerializer.Serialize(new[] { "feed/b", "feed/a" })
            };
            var reader = new ScuttlebuttNativeFeedReader();
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.False(sources.IsError, sources.Message);
            Assert.Equal(feed, sources.Result.Single().Name);

            var first = await reader.ReadNativeRecordsAsync(feed!, null, 1, connection);
            Assert.False(first.IsError, first.Message);
            Assert.Equal("feed/a", first.Result.Records.Single().NativeKey);
            Assert.NotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync(feed!, first.Result.ContinuationToken, 1, connection);
            Assert.False(second.IsError, second.Message);
            Assert.Equal("feed/b", second.Result.Records.Single().NativeKey);
            Assert.Null(second.Result.ContinuationToken);

            var found = await reader.QueryNativeRecordsAsync(feed!, "ScuttlebuttKey", "feed/b",
                ["ScuttlebuttValue", "ScuttlebuttFeedId"], 1, connection);
            Assert.False(found.IsError, found.Message);
            var record = found.Result.Single();
            Assert.Equal("retained ☄", record.Fields["ScuttlebuttValue"]);
            Assert.Equal(feed, record.Fields["ScuttlebuttFeedId"]);
            Assert.False(record.Fields.ContainsKey("ScuttlebuttKey"));

            var removed = new NativeConnection(connection) { ["keys"] = JsonSerializer.Serialize(new[] { "feed/deleted" }) };
            Assert.True((await reader.ReadNativeRecordsAsync(feed!, null, 1, removed)).IsError);
            Assert.True((await reader.ReadNativeRecordsAsync(feed!, first.Result.ContinuationToken, 1, removed)).IsError);
            var wrongFeed = "@" + (feed![1] == 'A' ? 'B' : 'A') + feed[2..];
            var foreign = new NativeConnection(connection) { ["feedId"] = wrongFeed };
            Assert.True((await reader.ListNativeDataSourcesAsync(foreign)).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = original;
        }
    }
}

[CollectionDefinition("Owned Scuttlebutt feed", DisableParallelization = true)]
public sealed class OwnedScuttlebuttFeedCollection { }
