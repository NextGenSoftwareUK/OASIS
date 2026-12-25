using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

/// <summary>The copy engine between two real SQLite files.</summary>
[TestClass]
public sealed class ReplicaBackfillTests
{
    private const ProviderType Sqlite = ProviderType.SQLLiteDBOASIS;
    private readonly Guid _actor = Guid.NewGuid();
    private readonly string _sourceId = "backfill-source-" + Guid.NewGuid().ToString("N");
    private DirectoryInfo _folder;
    private SQLLiteDBOASIS _source;
    private SQLLiteDBOASIS _target;

    [TestInitialize]
    public async Task Open()
    {
        _folder = Directory.CreateTempSubdirectory("replica-backfill-");
        _source = new SQLLiteDBOASIS($"Data Source={Path.Combine(_folder.FullName, "source.db")};Pooling=False");
        _target = new SQLLiteDBOASIS($"Data Source={Path.Combine(_folder.FullName, "target.db")};Pooling=False");
        Assert.IsFalse((await _source.ActivateProviderAsync()).IsError);
        Assert.IsFalse((await _target.ActivateProviderAsync()).IsError);
    }

    [TestCleanup]
    public async Task Close()
    {
        await _source.DeActivateProviderAsync();
        await _target.DeActivateProviderAsync();
        _source.Dispose();
        _target.Dispose();
        _folder.Delete(true);
    }

    [TestMethod]
    public async Task DryRunListsMissingRecordsAndWritesNothing()
    {
        var records = await SeedAsync(3);

        var report = await RunAsync(apply: false);

        Assert.AreEqual(3, report.Examined);
        Assert.AreEqual(0, report.Copied);
        CollectionAssert.AreEquivalent(records.Select(record => record.Id).ToList(), report.MissingIds.ToList());
        Assert.AreEqual(0, report.VerifiedIds.Count);
        Assert.IsNotNull(report.Warning);
        Assert.IsTrue(report.Finished);
        foreach (var record in records) Assert.IsNull(await NameOnTargetAsync(record.Id));
    }

    [TestMethod]
    public async Task ApplyCopiesOnlyConfirmedIdsAndReportsUnknownOnes()
    {
        var records = await SeedAsync(3);
        var unknown = Guid.NewGuid();

        var report = await RunAsync(apply: true, confirmed: new[] { records[0].Id, unknown }, requireConfirmation: true);

        Assert.AreEqual(1, report.Copied);
        CollectionAssert.AreEqual(new[] { records[0].Id }, report.VerifiedIds.ToList());
        CollectionAssert.AreEqual(new[] { unknown }, report.UnknownConfirmedIds.ToList());
        Assert.AreEqual(records[0].Name, await NameOnTargetAsync(records[0].Id));
        Assert.IsNull(await NameOnTargetAsync(records[1].Id));
    }

    [TestMethod]
    public async Task LaterRunsVerifyCopiesAndNeverReplaceWhatDiffers()
    {
        var records = await SeedAsync(3);
        Assert.AreEqual(3, (await RunAsync(apply: true)).Copied);

        var again = await RunAsync(apply: true);
        Assert.AreEqual(0, again.Copied);
        Assert.AreEqual(3, again.VerifiedIds.Count);
        Assert.IsNull(again.Warning);

        var edit = Copy(records[0]);
        edit.Name = "changed on the source";
        await WriteAsync(_source, edit, records[0], ConditionalHolonOperation.Save);
        await WriteAsync(_source, Copy(records[1]), records[1], ConditionalHolonOperation.SoftDelete);

        var report = await RunAsync(apply: true, skip: new[] { records[2].Id });
        CollectionAssert.AreEquivalent(new[] { records[0].Id, records[1].Id }, report.DifferentIds.ToList());
        CollectionAssert.AreEqual(new[] { records[2].Id }, report.SkippedIds.ToList());
        Assert.AreEqual(0, report.Copied);
        Assert.AreEqual(records[0].Name, await NameOnTargetAsync(records[0].Id));
        Assert.AreEqual(records[1].Name, await NameOnTargetAsync(records[1].Id));
    }

    [TestMethod]
    public async Task ARecordDeletedOnTheSourceAndAbsentFromTheTargetIsNotCopied()
    {
        var records = await SeedAsync(1);
        await WriteAsync(_source, Copy(records[0]), records[0], ConditionalHolonOperation.SoftDelete);

        var report = await RunAsync(apply: true);

        Assert.AreEqual(1, report.Deleted);
        Assert.AreEqual(0, report.Copied);
        Assert.AreEqual(0, report.MissingIds.Count);
        Assert.IsNull(await NameOnTargetAsync(records[0].Id));
    }

    [TestMethod]
    public async Task ARunStopsAtItsLimitAndResumesAfterTheCursor()
    {
        var records = await SeedAsync(3);

        var first = await RunAsync(apply: true, limit: 2);
        Assert.AreEqual(2, first.Examined);
        Assert.IsFalse(first.Finished);
        var second = await RunAsync(apply: true, limit: 2, after: first.LastId);
        Assert.AreEqual(1, second.Examined);
        Assert.IsTrue(second.Finished);

        foreach (var record in records) Assert.AreEqual(record.Name, await NameOnTargetAsync(record.Id));
    }

    [TestMethod]
    public async Task AnUnreadableSourceIsReportedAsAFailure()
    {
        var records = await SeedAsync(1);
        await BreakAsync("source.db");

        var report = await RunAsync(apply: true, ids: new[] { records[0].Id });

        Assert.AreEqual("SOURCE_UNREADABLE", report.Failed.Single().Code);
        Assert.AreEqual(0, report.Copied);
    }

    [TestMethod]
    public async Task AnUnreadableTargetIsReportedAndNothingIsWritten()
    {
        var records = await SeedAsync(1);
        await BreakAsync("target.db");

        var report = await RunAsync(apply: true);

        Assert.AreEqual(records[0].Id, report.Failed.Single().Id);
        Assert.AreEqual("TARGET_UNREADABLE", report.Failed.Single().Code);
        Assert.AreEqual(0, report.MissingIds.Count);
    }

    [TestMethod]
    public async Task TheTargetsOwnRefusalIsReportedWithItsCode()
    {
        // The target wrote this record itself and then removed it, so it refuses a first copy.
        var record = New("removed on the target");
        var written = await WriteAsync(_target, Copy(record), null, ConditionalHolonOperation.Save);
        var softened = await WriteAsync(_target, Copy(written), written, ConditionalHolonOperation.SoftDelete);
        await WriteAsync(_target, Copy(softened), softened, ConditionalHolonOperation.HardDelete);
        await WriteAsync(_source, Copy(record), null, ConditionalHolonOperation.Save);

        var report = await RunAsync(apply: true);

        Assert.AreEqual("COSMIC_REPLICA_LINEAGE_CONFLICT", report.Failed.Single().Code);
        Assert.AreEqual(0, report.Copied);
        Assert.IsNull(await NameOnTargetAsync(record.Id));
    }

    [TestMethod]
    public async Task ARefusedRecordDoesNotStopTheRun()
    {
        await SeedAsync(2);

        var thrown = await RunAsync(apply: true,
            initialize: (_, _) => throw new InvalidDataException("No committed source revision."));
        Assert.AreEqual(2, thrown.Failed.Count);
        Assert.IsTrue(thrown.Failed.All(failure => failure.Code == "SOURCE_NOT_REPLICABLE"));

        var silent = await RunAsync(apply: true,
            initialize: (_, _) => Task.FromResult<OASISResult<IEnumerable<IHolon>>>(null));
        Assert.IsTrue(silent.Failed.All(failure => failure.Code == "NO_RESULT"));
        Assert.AreEqual(2, silent.Failed.Count);
    }

    [TestMethod]
    public async Task InvalidOptionsAreRefused()
    {
        var operatorId = Guid.NewGuid();
        foreach (var options in new[]
                 {
                     Options(Guid.Empty, false, 1, false),
                     Options(operatorId, false, 0, false),
                     Options(operatorId, false, ReplicaBackfill.MaxLimit + 1, false),
                     Options(operatorId, true, 1, true)
                 })
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => ReplicaBackfill.RunAsync(options,
                _source.ReadHolonIdsAfterAsync, _source, _target, Initialize));
    }

    [TestMethod]
    public async Task RefillRefusesARateOutsideOneToFifty()
    {
        foreach (var rate in new[] { 0, 51 })
        {
            await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() => HolonReplicaRefill.RunBatchAsync(
                null, _source, _target, null, rate, TimeSpan.FromSeconds(1), _ => { }));
            await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() => HolonReplicaRefill.CopyBackAsync(
                _source, _target, _actor, false, 10, rate, Guid.Empty, null));
        }
    }

    [TestMethod]
    public async Task CopyBackRefusesStoresItCannotUse()
    {
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => HolonReplicaRefill.CopyBackAsync(
            null, _target, _actor, false, 10, 50, Guid.Empty, null));
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => HolonReplicaRefill.CopyBackAsync(
            _source, null, _actor, false, 10, 50, Guid.Empty, null));
        // Two files of one kind are not a main store and its copy.
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => HolonReplicaRefill.CopyBackAsync(
            _source, _target, _actor, false, 10, 50, Guid.Empty, null));
    }

    private ReplicaBackfillOptions Options(Guid operatorId, bool apply, int limit, bool requireConfirmation,
        IReadOnlyCollection<Guid> confirmed = null, Guid after = default)
        => new(operatorId, _sourceId, Sqlite, Sqlite, apply, limit, TimeSpan.Zero, after, confirmed, requireConfirmation);

    private Task<OASISResult<IEnumerable<IHolon>>> Initialize(CommittedHolonReplicaRequest request, CancellationToken token)
        => ((ICommittedHolonReplicaInitializationStorageProvider)_target).InitializeCommittedHolonReplicaAsync(request, token);

    private Task<ReplicaBackfillReport> RunAsync(bool apply, IReadOnlyCollection<Guid> confirmed = null,
        bool requireConfirmation = false, int limit = 100, Guid after = default, IReadOnlyCollection<Guid> skip = null,
        Guid[] ids = null,
        Func<CommittedHolonReplicaRequest, CancellationToken, Task<OASISResult<IEnumerable<IHolon>>>> initialize = null)
        => ReplicaBackfill.RunAsync(Options(_actor, apply, limit, requireConfirmation, confirmed, after),
            ids == null ? _source.ReadHolonIdsAfterAsync : (_, _, _) => Task.FromResult<IReadOnlyList<Guid>>(ids),
            _source, _target, initialize ?? Initialize, skip);

    private async Task<List<IHolon>> SeedAsync(int count)
    {
        var records = new List<IHolon>();
        for (var index = 0; index < count; index++)
            records.Add(await WriteAsync(_source, New("record " + index), null, ConditionalHolonOperation.Save));
        return records;
    }

    private async Task<string> NameOnTargetAsync(Guid id)
        => (await _target.LoadHolonAsync(id, loadChildren: false)).Result?.Name;

    // Takes the record table away, so every load from that file fails natively.
    private async Task BreakAsync(string file)
    {
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(_folder.FullName, file)};Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "ALTER TABLE Holon RENAME TO HolonUnavailable";
        await command.ExecuteNonQueryAsync();
    }

    private static Holon New(string name) => new() { Id = Guid.NewGuid(), Name = name };
    private static Holon Copy(IHolon value) => StoredRecordJson.Project<Holon>(value);

    private async Task<IHolon> WriteAsync(SQLLiteDBOASIS store, IHolon value, IHolon predecessor,
        ConditionalHolonOperation operation)
    {
        var expected = predecessor == null ? (Guid?)null : CosmicConcurrency.GetProviderRevisionId(predecessor, Sqlite);
        var result = await ((IConditionalHolonStorageProvider)store).ExecuteConditionalHolonWriteAsync(
            new ConditionalHolonWriteRequest(new ConditionalHolonWrite(Guid.NewGuid(), _actor, Sqlite,
                new[] { new HolonWriteCondition(value.Id, expected) }), operation, new[] { value }, saveChildren: false));
        Assert.IsFalse(result.IsError, result.Message);
        return result.Result.Single();
    }
}
