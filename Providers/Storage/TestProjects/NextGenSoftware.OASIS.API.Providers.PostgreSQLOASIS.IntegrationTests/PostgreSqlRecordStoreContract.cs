using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

/// <summary>
/// The record store against a real server, for PostgreSQLOASIS and every provider that shares its table. Each
/// provider's test project names its own class and connection variable. A missing connection string fails the run.
/// </summary>
public abstract class PostgreSqlRecordStoreContract
{
    /// <summary>Environment variable holding the server's connection string.</summary>
    protected abstract string Variable { get; }

    /// <summary>A new, activated provider on that connection string.</summary>
    protected abstract Task<IOASISRecordStore> Open(string connectionString);

    private const string Application = "oasis-record-store-test";
    private string ConnectionString
    {
        get
        {
            var text = Environment.GetEnvironmentVariable(Variable);
            Assert.IsFalse(string.IsNullOrWhiteSpace(text), Variable + " is required.");
            return new NpgsqlConnectionStringBuilder(text) { ApplicationName = Application }.ConnectionString;
        }
    }

    private Task<IOASISRecordStore> Store() => Open(ConnectionString);

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static string NewPrefix() => "test/" + Guid.NewGuid().ToString("N") + "/";

    [TestMethod]
    public async Task Activation_reads_a_durable_private_primary()
    {
        var capabilities = (await Store()).RecordStoreCapabilities;
        Assert.IsTrue(capabilities.SurvivesRestart);
        Assert.IsTrue(capabilities.IsShared);
        Assert.IsTrue(capabilities.HasLinearizableReads);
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
        Assert.AreNotEqual(created.Revision, replaced.Revision);
        Assert.AreEqual(RecordWriteOutcome.Conflict, (await store.ReplaceIfRevisionAsync(id, created.Revision, Bytes("stale"))).Outcome);
        Assert.AreEqual(RecordWriteOutcome.Conflict, (await store.DeleteIfRevisionAsync(id, created.Revision)).Outcome);

        var read = await store.GetAsync(id);
        CollectionAssert.AreEqual(Bytes("two"), read.Data);
        Assert.AreEqual(replaced.Revision, read.Revision);

        Assert.AreEqual(RecordWriteOutcome.Done, (await store.DeleteIfRevisionAsync(id, replaced.Revision)).Outcome);
        Assert.IsNull(await store.GetAsync(id));
        var again = await store.CreateIfAbsentAsync(id, Bytes("three"));
        Assert.AreEqual(RecordWriteOutcome.Conflict, (await store.ReplaceIfRevisionAsync(id, replaced.Revision, Bytes("old"))).Outcome);
        Assert.AreEqual(RecordWriteOutcome.Done, (await store.DeleteIfRevisionAsync(id, again.Revision)).Outcome);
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
    public async Task Listing_pages_through_one_prefix_in_order_and_nothing_else()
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
    public async Task A_write_whose_server_session_is_killed_part_way_is_unknown_and_reads_show_the_old_record()
    {
        var store = await Store();
        var id = NewPrefix() + "killed";
        var created = await store.CreateIfAbsentAsync(id, Bytes("before"));
        await using var holder = await LockRow(id);

        var write = Task.Run(() => store.ReplaceIfRevisionAsync(id, created.Revision, Bytes("after")));
        var blocked = await BlockedSession(holder.Connection);
        await using (var kill = new NpgsqlCommand("SELECT pg_terminate_backend(@pid)", holder.Observer))
        {
            kill.Parameters.AddWithValue("pid", blocked);
            Assert.IsTrue((bool)(await kill.ExecuteScalarAsync())!);
        }

        Assert.AreEqual(RecordWriteOutcome.Unknown, (await write).Outcome);
        await holder.Release();
        CollectionAssert.AreEqual(Bytes("before"), (await store.GetAsync(id)).Data);
    }

    [TestMethod]
    public async Task A_write_cancelled_part_way_is_unknown_and_reads_show_the_old_record()
    {
        var store = await Store();
        var id = NewPrefix() + "cancelled";
        var created = await store.CreateIfAbsentAsync(id, Bytes("before"));
        await using var holder = await LockRow(id);
        using var cancel = new CancellationTokenSource();

        var write = Task.Run(() => store.ReplaceIfRevisionAsync(id, created.Revision, Bytes("after"), cancel.Token));
        await BlockedSession(holder.Connection);
        cancel.Cancel();

        Assert.AreEqual(RecordWriteOutcome.Unknown, (await write).Outcome);
        await holder.Release();
        CollectionAssert.AreEqual(Bytes("before"), (await store.GetAsync(id)).Data);
    }

    private sealed class RowLock : IAsyncDisposable
    {
        public required NpgsqlConnection Connection { get; init; }
        public required NpgsqlConnection Observer { get; init; }
        public required NpgsqlTransaction Transaction { get; init; }
        private bool _released;
        public async Task Release()
        {
            if (_released) return;
            _released = true;
            await Transaction.RollbackAsync();
        }
        public async ValueTask DisposeAsync()
        {
            await Release();
            await Transaction.DisposeAsync();
            await Connection.DisposeAsync();
            await Observer.DisposeAsync();
        }
    }

    private async Task<RowLock> LockRow(string id)
    {
        var text = new NpgsqlConnectionStringBuilder(ConnectionString) { ApplicationName = "oasis-record-store-lock" }.ConnectionString;
        var connection = new NpgsqlConnection(text);
        var observer = new NpgsqlConnection(text);
        await connection.OpenAsync();
        await observer.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        await using var select = new NpgsqlCommand("SELECT 1 FROM oasis_records WHERE id=@id FOR UPDATE", connection, transaction);
        select.Parameters.AddWithValue("id", Bytes(id));
        Assert.IsNotNull(await select.ExecuteScalarAsync());
        return new RowLock { Connection = connection, Observer = observer, Transaction = transaction };
    }

    /// <summary>Waits until the store's own session is blocked by the lock holder and returns its process id.</summary>
    private async Task<int> BlockedSession(NpgsqlConnection holder)
    {
        await using var observer = new NpgsqlConnection(ConnectionString.Replace(Application, "oasis-record-store-observer"));
        await observer.OpenAsync();
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var find = new NpgsqlCommand(
                "SELECT pid FROM pg_stat_activity WHERE application_name=@name AND @holder = ANY(pg_blocking_pids(pid))", observer);
            find.Parameters.AddWithValue("name", Application);
            find.Parameters.AddWithValue("holder", holder.ProcessID);
            if (await find.ExecuteScalarAsync() is int pid) return pid;
            await Task.Delay(50);
        }
        Assert.Fail("The write never blocked behind the row lock.");
        return 0;
    }
}
