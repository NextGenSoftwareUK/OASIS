using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

/// <summary>Atomic optimistic concurrency on a real PostgreSQL: expected revisions, an idempotency receipt per
/// operation id, tombstones and hard deletes, and a same-operation race.</summary>
[TestClass, DoNotParallelize]
public class PostgreSqlConditionalWriteNativeTests
{
    private static ProviderType _authority;
    private static string Deleted => _authority == ProviderType.PgVectorOASIS ? "(doc->>'IsDeleted')::boolean" : "is_deleted";

    private static ConditionalHolonWriteRequest Request(Guid operation, ConditionalHolonOperation kind, Holon root, Guid? expected)
        => new(new ConditionalHolonWrite(operation, Guid.NewGuid(), _authority, new[] { new HolonWriteCondition(root.Id, expected) }),
            kind, new[] { root }, saveChildren: false);

    private static async Task<long> Count(string connection, string sql)
    {
        await using var native = new NpgsqlConnection(connection);
        await native.OpenAsync();
        await using var command = new NpgsqlCommand(sql, native);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static string? Connection(string variable)
    {
        var connection = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(connection)) Assert.Inconclusive("Disposable CI database connection (" + variable + ") required.");
        return connection;
    }

    [TestMethod]
    public async Task PostgreSqlExpectedRevisionsReceiptsTombstonesAndRacesAreAtomic()
    {
        var connection = Connection("OASIS_POSTGRES_CONDITIONAL_CONNECTION")!;
        var provider = new PostgreSQLOASIS(connection);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        await Scenario(provider, ProviderType.PostgreSQLOASIS, connection);
        await UnitOfWork(provider, ProviderType.PostgreSQLOASIS, connection);
    }

    /// <summary>An inheritor of the shared implementation, on a different engine and under its own authority.</summary>
    [TestMethod]
    public async Task NeonInheritsTheSameAtomicConditionalWrites()
    {
        var connection = Connection("OASIS_NEON_CONDITIONAL_CONNECTION")!;
        var provider = new NextGenSoftware.OASIS.API.Providers.NeonOASIS.NeonOASIS(connection, usePooler: false);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        await Scenario(provider, ProviderType.NeonOASIS, connection);
        await UnitOfWork(provider, ProviderType.NeonOASIS, connection);
    }

    [TestMethod]
    public async Task CockroachDbInheritsTheSameAtomicConditionalWrites()
    {
        var connection = Connection("OASIS_COCKROACH_CONDITIONAL_CONNECTION")!;
        var provider = new NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS.CockroachDBOASIS(connection);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        await Scenario(provider, ProviderType.CockroachDBOASIS, connection);
        await UnitOfWork(provider, ProviderType.CockroachDBOASIS, connection);
    }

    [TestMethod]
    public async Task TimescaleDbInheritsTheSameAtomicConditionalWrites()
    {
        var connection = Connection("OASIS_TIMESCALE_CONDITIONAL_CONNECTION")!;
        var provider = new NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.TimescaleDBOASIS(connection);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        await Scenario(provider, ProviderType.TimescaleDBOASIS, connection);
        await UnitOfWork(provider, ProviderType.TimescaleDBOASIS, connection);
    }

    [TestMethod]
    public async Task FlyIOInheritsTheSameAtomicConditionalWrites()
    {
        var connection = Connection("OASIS_FLY_CONDITIONAL_CONNECTION")!;
        var provider = new NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.FlyIOOASIS(connection);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        await Scenario(provider, ProviderType.FlyIOOASIS, connection);
        await UnitOfWork(provider, ProviderType.FlyIOOASIS, connection);
    }

    [TestMethod]
    public async Task NileInheritsTheSameAtomicConditionalWrites()
    {
        var connection = Connection("OASIS_NILE_CONDITIONAL_CONNECTION")!;
        var provider = new NextGenSoftware.OASIS.API.Providers.NileOASIS.NileOASIS(connection);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        await Scenario(provider, ProviderType.NileOASIS, connection);
        await UnitOfWork(provider, ProviderType.NileOASIS, connection);
    }

    [TestMethod]
    public async Task PgVectorSharesTheSameAtomicConditionalWrites()
    {
        var connection = Connection("OASIS_PGVECTOR_CONDITIONAL_CONNECTION")!;
        var provider = new NextGenSoftware.OASIS.API.Providers.PgVectorOASIS.PgVectorOASIS(connection);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        await Scenario(provider, ProviderType.PgVectorOASIS, connection);
        await UnitOfWork(provider, ProviderType.PgVectorOASIS, connection);
    }

    private static async Task Scenario<TProvider>(TProvider provider, ProviderType Authority, string connection) where TProvider : NextGenSoftware.OASIS.API.Core.OASISStorageProviderBase, IConditionalHolonStorageProvider, IConditionalHolonUnitOfWorkStorageProvider, ICosmicUniqueKeyStorageProvider, IConditionalHolonWriteRecoveryStorageProvider
    {
        _authority = Authority;
        var root = new Holon { Id = Guid.NewGuid(), Name = "conditional one", IsActive = true };

        // Create-only: expected null.
        var create = Request(Guid.NewGuid(), ConditionalHolonOperation.Save, root, null);
        var created = await provider.ExecuteConditionalHolonWriteAsync(create);
        Assert.IsFalse(created.IsError, created.Message + created.Exception);
        var first = (Holon)created.Result.Single();
        var revision = CosmicConcurrency.GetProviderRevisionId(first, Authority);
        Assert.IsNotNull(revision);

        // Replay of the same operation returns the stored receipt and writes nothing.
        var receipts = await Count(connection, "SELECT count(*) FROM oasis_write_receipts");
        var replay = await provider.ExecuteConditionalHolonWriteAsync(create);
        Assert.IsFalse(replay.IsError, replay.Message + replay.Exception);
        Assert.AreEqual(first.VersionId, replay.Result.Single().VersionId);
        Assert.AreEqual(receipts, await Count(connection, "SELECT count(*) FROM oasis_write_receipts"));

        // The same operation id with different content is refused.
        var changed = new Holon { Id = root.Id, Name = "different content", IsActive = true };
        var reused = await provider.ExecuteConditionalHolonWriteAsync(Request(create.Write.OperationId, ConditionalHolonOperation.Save, changed, null));
        Assert.IsTrue(reused.IsError);
        Assert.AreEqual("COSMIC_OPERATION_ID_REUSED", reused.ErrorCode);

        var changed0 = new Holon { Id = root.Id, Name = "different content", IsActive = true };
        // Recovery: the committed operation is provable from its receipt; an unknown one is Absent; other content is refused.
        IConditionalHolonWriteRecoveryStorageProvider recovery = provider;
        var committedOutcome = await recovery.ReadConditionalHolonWriteOutcomeAsync(create);
        Assert.IsFalse(committedOutcome.IsError, committedOutcome.Message + committedOutcome.Exception);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, committedOutcome.Result.ReceiptState);
        var neverRun = await recovery.ReadConditionalHolonWriteOutcomeAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save,
            new Holon { Id = Guid.NewGuid(), Name = "never run", IsActive = true }, null));
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, neverRun.Result.ReceiptState);
        var wrongContent = await recovery.ReadConditionalHolonWriteOutcomeAsync(Request(create.Write.OperationId, ConditionalHolonOperation.Save, changed0, null));
        Assert.IsTrue(wrongContent.IsError);

        // Create-only against an existing row is a concurrency conflict and mutates nothing.
        var again = await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save,
            new Holon { Id = root.Id, Name = "second creator", IsActive = true }, null));
        Assert.AreEqual("COSMIC_CONCURRENCY_CONFLICT", again.ErrorCode);

        // A correct expected revision updates; a stale one conflicts.
        var update = new Holon { Id = root.Id, Name = "conditional two", IsActive = true };
        var updated = await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save, update, revision));
        Assert.IsFalse(updated.IsError, updated.Message + updated.Exception);
        var second = (Holon)updated.Result.Single();
        var secondRevision = CosmicConcurrency.GetProviderRevisionId(second, Authority);
        Assert.AreNotEqual(revision, secondRevision);
        var stale = await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save,
            new Holon { Id = root.Id, Name = "stale writer", IsActive = true }, revision));
        Assert.AreEqual("COSMIC_CONCURRENCY_CONFLICT", stale.ErrorCode);
        var stored = await provider.LoadHolonAsync(root.Id);
        Assert.AreEqual("conditional two", stored.Result.Name);

        // Soft delete leaves a tombstone; an active save cannot overwrite it.
        var tombstoned = await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.SoftDelete, second, secondRevision));
        Assert.IsFalse(tombstoned.IsError, tombstoned.Message + tombstoned.Exception);
        Assert.AreEqual(1L, await Count(connection, $"SELECT count(*) FROM oasis_holons WHERE id='{root.Id}' AND {Deleted}"));
        var tombstone = (Holon)tombstoned.Result.Single();
        var overwrite = await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save,
            new Holon { Id = root.Id, Name = "zombie", IsActive = true }, CosmicConcurrency.GetProviderRevisionId(tombstone, Authority)));
        Assert.IsTrue(overwrite.IsError);

        // Hard delete removes the row.
        var hard = await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.HardDelete, tombstone,
            CosmicConcurrency.GetProviderRevisionId(tombstone, Authority)));
        Assert.IsFalse(hard.IsError, hard.Message + hard.Exception);
        Assert.AreEqual(0L, await Count(connection, $"SELECT count(*) FROM oasis_holons WHERE id='{root.Id}'"));

        // A concurrent same-operation race converges on exactly one committed row.
        var raced = new Holon { Id = Guid.NewGuid(), Name = "race", IsActive = true };
        var race = Request(Guid.NewGuid(), ConditionalHolonOperation.Save, raced, null);
        var results = await Task.WhenAll(provider.ExecuteConditionalHolonWriteAsync(race), provider.ExecuteConditionalHolonWriteAsync(race));
        Assert.IsTrue(results.Any(result => !result.IsError), "One racing writer must win.");
        var settled = await provider.ExecuteConditionalHolonWriteAsync(race);
        Assert.IsFalse(settled.IsError, settled.Message + settled.Exception);
        Assert.AreEqual(1L, await Count(connection, $"SELECT count(*) FROM oasis_holons WHERE id='{raced.Id}'"));
        Assert.AreEqual(1L, await Count(connection, $"SELECT count(*) FROM oasis_write_receipts WHERE operation_id='{race.Write.OperationId}'"));
    }

    private static async Task UnitOfWork<TProvider>(TProvider provider, ProviderType authority, string connection) where TProvider : NextGenSoftware.OASIS.API.Core.OASISStorageProviderBase, IConditionalHolonStorageProvider, IConditionalHolonUnitOfWorkStorageProvider, ICosmicUniqueKeyStorageProvider, IConditionalHolonWriteRecoveryStorageProvider
    {
        _authority = authority;
        var a = new Holon { Id = Guid.NewGuid(), Name = "uow a", IsActive = true };
        var b = new Holon { Id = Guid.NewGuid(), Name = "uow b", IsActive = true };
        var createdA = (Holon)(await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save, a, null))).Result.Single();
        var createdB = (Holon)(await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save, b, null))).Result.Single();
        var revA = CosmicConcurrency.GetProviderRevisionId(createdA, authority);
        var revB = CosmicConcurrency.GetProviderRevisionId(createdB, authority);

        ConditionalHolonUnitOfWorkRequest Uow(Guid operation, Holon saveA, Guid? expectA, Holon deleteB, Guid? expectB, params CosmicUniqueKeyClaim[] claims)
            => new(new ConditionalHolonWrite(operation, Guid.NewGuid(), authority,
                    new[] { new HolonWriteCondition(saveA.Id, expectA), new HolonWriteCondition(deleteB.Id, expectB) }),
                new[] { new ConditionalHolonUnitOfWorkEntry(saveA, ConditionalHolonOperation.Save),
                        new ConditionalHolonUnitOfWorkEntry(deleteB, ConditionalHolonOperation.SoftDelete) }, null, claims);

        // Stale delete revision: the whole unit refuses and A is NOT updated.
        var stale = await provider.ExecuteConditionalHolonUnitOfWorkAsync(Uow(Guid.NewGuid(),
            new Holon { Id = a.Id, Name = "uow a2", IsActive = true }, revA, createdB, Guid.NewGuid()));
        Assert.AreEqual("COSMIC_CONCURRENCY_CONFLICT", stale.ErrorCode);
        Assert.AreEqual("uow a", (await provider.LoadHolonAsync(a.Id)).Result.Name);

        // Commit: save A, tombstone B, claim a unique key, in one transaction.
        var operation = Guid.NewGuid();
        var request = Uow(operation, new Holon { Id = a.Id, Name = "uow a2", IsActive = true }, revA, createdB, revB, new CosmicUniqueKeyClaim(a.Id, "email", "a@example.test"));
        var done = await provider.ExecuteConditionalHolonUnitOfWorkAsync(request);
        Assert.IsFalse(done.IsError, done.Message + done.Exception);
        Assert.AreEqual(2, done.Result.Count());
        Assert.AreEqual("uow a2", (await provider.LoadHolonAsync(a.Id)).Result.Name);
        Assert.AreEqual(1L, await Count(connection, $"SELECT count(*) FROM oasis_holons WHERE id='{b.Id}' AND {Deleted}"));
        Assert.AreEqual(a.Id, (await provider.FindUniqueKeyHolderAsync("email", "a@example.test")).Result);

        // Replay returns the same outcome without mutating; different content under the id is refused.
        var receipts = await Count(connection, "SELECT count(*) FROM oasis_write_receipts");
        var replay = await provider.ExecuteConditionalHolonUnitOfWorkAsync(request);
        Assert.IsFalse(replay.IsError, replay.Message + replay.Exception);
        Assert.AreEqual(receipts, await Count(connection, "SELECT count(*) FROM oasis_write_receipts"));
        var reused = await provider.ExecuteConditionalHolonUnitOfWorkAsync(Uow(operation, new Holon { Id = a.Id, Name = "other", IsActive = true }, revA, createdB, revB));
        Assert.AreEqual("COSMIC_OPERATION_ID_REUSED", reused.ErrorCode);

        // A second holon cannot take the same unique key, and nothing from that unit commits.
        var c = new Holon { Id = Guid.NewGuid(), Name = "uow c", IsActive = true };
        var d = new Holon { Id = Guid.NewGuid(), Name = "uow d", IsActive = true };
        var createdD = (Holon)(await provider.ExecuteConditionalHolonWriteAsync(Request(Guid.NewGuid(), ConditionalHolonOperation.Save, d, null))).Result.Single();
        var clash = await provider.ExecuteConditionalHolonUnitOfWorkAsync(Uow(Guid.NewGuid(), c, null, createdD,
            CosmicConcurrency.GetProviderRevisionId(createdD, authority), new CosmicUniqueKeyClaim(c.Id, "email", "a@example.test")));
        Assert.AreEqual("COSMIC_UNIQUE_KEY_CONFLICT", clash.ErrorCode);
        Assert.AreEqual(0L, await Count(connection, $"SELECT count(*) FROM oasis_holons WHERE id='{c.Id}'"));
        Assert.AreEqual(0L, await Count(connection, $"SELECT count(*) FROM oasis_holons WHERE id='{d.Id}' AND {Deleted}"));
    }
}
