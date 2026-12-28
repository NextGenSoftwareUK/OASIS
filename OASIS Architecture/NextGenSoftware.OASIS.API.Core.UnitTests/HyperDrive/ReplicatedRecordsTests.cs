using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public class ReplicatedRecordsTests
{
    // Exercises the Core logic; real stores are covered by the conformance suite.
    private sealed class MemoryStore : IOASISRecordStore
    {
        private readonly SortedDictionary<string, (byte[] Data, int Revision)> _records = new(System.StringComparer.Ordinal);
        private int _revision;
        public bool Down;
        public RecordStoreCapabilities RecordStoreCapabilities { get; } = new()
        { SurvivesRestart = true, HasAtomicWrites = true, HasLinearizableReads = true, ListsAreImmediate = true };

        private void Check() { if (Down) throw new System.IO.IOException("down"); }

        public Task<StoredRecord> GetAsync(string id, CancellationToken token = default)
        {
            Check();
            return Task.FromResult(_records.TryGetValue(id, out var r) ? new StoredRecord(id, r.Data, r.Revision.ToString()) : null);
        }

        public Task<StoredRecordPage> ListIdsAsync(string prefix, string cursor, int pageSize, CancellationToken token = default)
        {
            Check();
            var ids = _records.Keys.Where(k => k.StartsWith(prefix) && (cursor == null || string.CompareOrdinal(k, cursor) > 0))
                .Take(pageSize).ToList();
            return Task.FromResult(new StoredRecordPage(ids, ids.Count == pageSize ? ids[^1] : null));
        }

        public Task<RecordWriteResult> CreateIfAbsentAsync(string id, byte[] data, CancellationToken token = default)
        {
            Check();
            return Task.FromResult(_records.ContainsKey(id) ? new RecordWriteResult(RecordWriteOutcome.Conflict) : Put(id, data));
        }

        public Task<RecordWriteResult> ReplaceIfRevisionAsync(string id, string revision, byte[] data, CancellationToken token = default)
        {
            Check();
            return Task.FromResult(_records.TryGetValue(id, out var r) && r.Revision.ToString() == revision
                ? Put(id, data) : new RecordWriteResult(RecordWriteOutcome.Conflict));
        }

        public Task<RecordWriteResult> DeleteIfRevisionAsync(string id, string revision, CancellationToken token = default)
        {
            Check();
            if (!_records.TryGetValue(id, out var r) || r.Revision.ToString() != revision)
                return Task.FromResult(new RecordWriteResult(RecordWriteOutcome.Conflict));
            _records.Remove(id);
            return Task.FromResult(new RecordWriteResult(RecordWriteOutcome.Done, revision));
        }

        private RecordWriteResult Put(string id, byte[] data)
        {
            _records[id] = (data, ++_revision);
            return new RecordWriteResult(RecordWriteOutcome.Done, _revision.ToString());
        }
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static ReplicatedRecords From(MemoryStore source, string copyId, MemoryStore copy)
        => new(source, new Dictionary<string, IOASISRecordStore> { [copyId] = copy });

    [Fact]
    public async Task SavesMadeWhileACopyIsDownReachItLater()
    {
        MemoryStore source = new(), copy = new() { Down = true };
        var records = From(source, "b", copy);
        (await records.SaveAsync("x/1", Bytes("one"), 0)).Should().Be(RecordWriteOutcome.Done);
        (await records.SaveAsync("x/1", Bytes("two"), 1)).Should().Be(RecordWriteOutcome.Done);

        copy.Down = false;
        var delivery = await records.DeliverAsync("b");

        delivery.StillPending.Should().Be(0);
        var held = await From(copy, "a", source).LoadAsync("x/1");
        held.Version.Should().Be(2);
        held.Data.Should().Equal(Bytes("two"));
    }

    [Fact]
    public async Task ASaveOverAnOldVersionIsRefused()
    {
        var records = From(new MemoryStore(), "b", new MemoryStore());
        await records.SaveAsync("1", Bytes("one"), 0);
        (await records.SaveAsync("1", Bytes("late"), 0)).Should().Be(RecordWriteOutcome.Conflict);
    }

    [Fact]
    public async Task CopiesWrittenSeparatelyAreBothKept()
    {
        MemoryStore a = new(), b = new();
        ReplicatedRecords onA = From(a, "b", b), onB = From(b, "a", a);
        await onA.SaveAsync("1", Bytes("shared"), 0);
        await onA.DeliverAsync("b");
        await onA.SaveAsync("1", Bytes("from a"), 1);
        await onB.SaveAsync("1", Bytes("from b"), 1);

        var delivery = await onA.DeliverAsync("b");

        delivery.Diverged.Should().Equal("1");
        (await onA.LoadAsync("1")).Data.Should().Equal(Bytes("from a"));
        (await onB.LoadAsync("1")).Data.Should().Equal(Bytes("from b"));
    }

    [Fact]
    public async Task ASaveSentBackToItsSourceIsAlreadyThere()
    {
        MemoryStore a = new(), b = new();
        ReplicatedRecords onA = From(a, "b", b), onB = From(b, "a", a);
        await onA.SaveAsync("1", Bytes("one"), 0);
        await onA.DeliverAsync("b");
        await onB.SaveAsync("1", Bytes("two"), 1);
        (await onB.DeliverAsync("a")).StillPending.Should().Be(0);
        (await onA.LoadAsync("1")).Version.Should().Be(2);
    }
}
