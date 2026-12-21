using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS.UnitTests;

public sealed class ActivityPubPublicStatusImportTests
{
    [Fact]
    public async Task ImportsExactPublicPublisherStatusesAndProjectsTypedMetadata()
    {
        const string source = "mastodon-public-statuses";
        const string earlier = "117746010667745733";
        const string later = "117762358651459689";
        using var reader = new ActivityPubNativeSelectionReader();
        var connection = new NativeConnection
        {
            ["instanceUrl"] = "https://mastodon.social",
            ["publicStatusIds"] = later + "," + earlier
        };

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.False(sources.IsError, sources.Message);
        Assert.Equal(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.False(first.IsError, first.Message);
        Assert.Equal(earlier, first.Result.Records.Single().NativeKey);
        Assert.Equal("13179", first.Result.Records.Single().Fields["MastodonAccountId"]);
        Assert.NotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.False(second.IsError, second.Message);
        Assert.Equal(later, second.Result.Records.Single().NativeKey);
        Assert.Null(second.Result.ContinuationToken);

        var matches = await reader.QueryNativeRecordsAsync(source, "MastodonStatusId", later,
            ["MastodonCreatedAt", "MastodonStatusUrl", "MastodonVisibility", "MastodonLanguage"], 1, connection);
        Assert.False(matches.IsError, matches.Message);
        var record = matches.Result.Single();
        Assert.Equal(later, record.NativeKey);
        Assert.Equal(new DateTime(2026, 12, 10, 13, 56, 30, 173, DateTimeKind.Utc),
            record.Fields["MastodonCreatedAt"]);
        Assert.Equal("https://mastodon.social/@Mastodon/" + later, record.Fields["MastodonStatusUrl"]);
        Assert.Equal("public", record.Fields["MastodonVisibility"]);
        Assert.Equal("en", record.Fields["MastodonLanguage"]);
        Assert.Equal(4, record.Fields.Count);
        connection["publicStatusIds"] = earlier;
        var stale = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.True(stale.IsError, "An existing cursor must reject a different exact-ID selection.");
    }
}
