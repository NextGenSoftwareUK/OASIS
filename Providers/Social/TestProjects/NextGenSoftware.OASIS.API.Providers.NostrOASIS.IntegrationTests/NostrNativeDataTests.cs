using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.NostrOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class NostrNativeDataTests
{
    [TestMethod]
    public async Task PagesAndVirtuallyMapsVerifiedPublicNotesOnTheRealRelay()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var url = Environment.GetEnvironmentVariable("OASIS_TRACK4_NOSTR_RELAY")
            ?? throw new InvalidOperationException("The disposable CI relay is required.");
        Assert.IsTrue(new Uri(url).IsLoopback);
        using var publisher = new NostrOASIS(new[] { url }, new string('0', 63) + "1");
        var text = "Track 4 note " + Guid.NewGuid().ToString("N");
        var note = await publisher.PublishNoteAsync(text);
        var other = await publisher.PublishNoteAsync(text + " second");
        Assert.IsFalse(note.IsError, note.Message);
        Assert.IsFalse(other.IsError, other.Message);

        var wasPrivateAllowed = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            using var provider = new NostrOASIS();
            INativeDataQueryProvider reader = provider;
            var connection = new NativeConnection { ["relayUrl"] = url, ["eventIds"] = note.Result + "," + other.Result };
            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(2L, sources.Result.Single().EstimatedRecordCount);

            var first = await reader.ReadNativeRecordsAsync("notes", null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            Assert.IsNotNull(first.Result.ContinuationToken);
            var second = await reader.ReadNativeRecordsAsync("notes", first.Result.ContinuationToken, 1, connection);
            Assert.IsFalse(second.IsError, second.Message);
            CollectionAssert.AreEqual(new[] { note.Result, other.Result }.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
                first.Result.Records.Concat(second.Result.Records).Select(record => record.NativeKey).ToArray());

            var match = await reader.QueryNativeRecordsAsync("notes", "content", text, new[] { "publicKey" }, 1, connection);
            Assert.IsFalse(match.IsError, match.Message);
            var row = match.Result.Single();
            Assert.AreEqual(note.Result, row.NativeKey);
            Assert.AreEqual(publisher.StoragePublicKeyHex, row.Fields.Single().Value);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = wasPrivateAllowed;
        }
    }
}
