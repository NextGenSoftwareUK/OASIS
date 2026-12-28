using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.ValKeyOASIS.IntegrationTests;

/// <summary>The record store against a real Valkey server. A missing connection string fails the run.</summary>
[TestClass]
public class ValKeyRecordStoreNativeTests
{
    private static string ConnectionString
    {
        get
        {
            var text = Environment.GetEnvironmentVariable("VALKEYOASIS_CONNECTIONSTRING");
            Assert.IsFalse(string.IsNullOrWhiteSpace(text), "VALKEYOASIS_CONNECTIONSTRING is required.");
            return text!;
        }
    }

    private static readonly byte[] StorageKey = RandomNumberGenerator.GetBytes(32);

    private static async Task<ValKeyOASIS> Store()
    {
        var store = new ValKeyOASIS(ConnectionString, () => (byte[])StorageKey.Clone());
        var activated = await store.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        return store;
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static string NewPrefix() => "test/" + Guid.NewGuid().ToString("N") + "/";

    [TestMethod]
    public async Task Activation_reads_a_durable_shared_primary()
    {
        var capabilities = (await Store()).RecordStoreCapabilities;
        Assert.IsTrue(capabilities.SurvivesRestart);
        Assert.IsTrue(capabilities.CanVote);
    }

    [TestMethod]
    public async Task Create_read_replace_and_delete_follow_revisions()
    {
        var store = await Store();
        var id = NewPrefix() + "record";
        Assert.IsNull(await store.GetAsync(id));
        Assert.AreEqual(RecordWriteOutcome.NotFound, (await store.ReplaceIfRevisionAsync(id, "none", Bytes("x"))).Outcome);
        var created = await store.CreateIfAbsentAsync(id, Bytes("one"));
        Assert.AreEqual(RecordWriteOutcome.Done, created.Outcome);
        Assert.AreEqual(RecordWriteOutcome.Conflict, (await store.CreateIfAbsentAsync(id, Bytes("other"))).Outcome);
        var replaced = await store.ReplaceIfRevisionAsync(id, created.Revision, Bytes("two"));
        Assert.AreEqual(RecordWriteOutcome.Done, replaced.Outcome);
        Assert.AreEqual(RecordWriteOutcome.Conflict, (await store.DeleteIfRevisionAsync(id, created.Revision)).Outcome);
        var read = await store.GetAsync(id);
        CollectionAssert.AreEqual(Bytes("two"), read.Data);
        Assert.AreEqual(replaced.Revision, read.Revision);
        Assert.AreEqual(RecordWriteOutcome.Done, (await store.DeleteIfRevisionAsync(id, replaced.Revision)).Outcome);
        Assert.IsNull(await store.GetAsync(id));
        Assert.AreEqual(0, (await store.ListIdsAsync(id, null!, 10)).Ids.Count);
    }

    [TestMethod]
    public async Task Two_concurrent_creators_and_two_concurrent_replacers_have_one_winner_each()
    {
        var first = await Store();
        var second = await Store();
        var prefix = NewPrefix();
        for (var round = 0; round < 50; round++)
        {
            var id = prefix + round;
            var created = await Task.WhenAll(
                Task.Run(() => first.CreateIfAbsentAsync(id, Bytes("first"))),
                Task.Run(() => second.CreateIfAbsentAsync(id, Bytes("second"))));
            Assert.AreEqual(1, created.Count(result => result.Outcome == RecordWriteOutcome.Done));
            Assert.AreEqual(1, created.Count(result => result.Outcome == RecordWriteOutcome.Conflict));
            var revision = created.Single(result => result.Outcome == RecordWriteOutcome.Done).Revision;
            var replaced = await Task.WhenAll(
                Task.Run(() => first.ReplaceIfRevisionAsync(id, revision, Bytes("a"))),
                Task.Run(() => second.ReplaceIfRevisionAsync(id, revision, Bytes("b"))));
            Assert.AreEqual(1, replaced.Count(result => result.Outcome == RecordWriteOutcome.Done));
            Assert.AreEqual(1, replaced.Count(result => result.Outcome == RecordWriteOutcome.Conflict));
        }
    }

    [TestMethod]
    public async Task Listing_pages_through_one_prefix_in_byte_order_and_nothing_else()
    {
        var store = await Store();
        var prefix = NewPrefix();
        var expected = new[] { "A", "B", "a", "b", "é", "中" }.Select(name => prefix + name).ToArray();
        foreach (var id in expected.Reverse()) await store.CreateIfAbsentAsync(id, Array.Empty<byte>());
        await store.CreateIfAbsentAsync(prefix.TrimEnd('/') + "0outside", Array.Empty<byte>());
        var listed = new List<string>();
        string? cursor = null;
        do
        {
            var page = await store.ListIdsAsync(prefix, cursor!, 2);
            Assert.IsTrue(page.Ids.Count <= 2);
            listed.AddRange(page.Ids);
            cursor = page.NextCursor;
        } while (cursor != null);
        CollectionAssert.AreEqual(expected, listed);
    }

    [TestMethod]
    public async Task A_write_given_up_while_the_server_is_paused_is_unknown_and_reads_settle_it()
    {
        var store = await Store();
        var id = NewPrefix() + "paused";
        var created = await store.CreateIfAbsentAsync(id, Bytes("before"));
        await using var control = await ConnectionMultiplexer.ConnectAsync(ConnectionString + ",allowAdmin=true");
        // Hold every client's writes, so the replace is sent but not answered when the caller gives up.
        await control.GetDatabase().ExecuteAsync("CLIENT", "PAUSE", "1500", "WRITE");
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var write = await store.ReplaceIfRevisionAsync(id, created.Revision, Bytes("after"), cancel.Token);
        Assert.AreEqual(RecordWriteOutcome.Unknown, write.Outcome);
        await Task.Delay(2500);
        // The server ran it once unpaused: exactly why an unheard write must be read, never assumed to have failed.
        CollectionAssert.AreEqual(Bytes("after"), (await store.GetAsync(id)).Data);
    }
}
