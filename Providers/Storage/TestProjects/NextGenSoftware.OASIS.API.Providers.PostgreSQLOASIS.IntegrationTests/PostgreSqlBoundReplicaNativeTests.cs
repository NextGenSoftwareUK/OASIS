using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public class PostgreSqlBoundReplicaNativeTests
{
    [TestMethod]
    public async Task PostgresBindsAndAtomicallyReplaysAnExactCommittedReplica()
    {
        var connectionString = Environment.GetEnvironmentVariable("POSTGRESQLOASIS_CONNECTIONSTRING")
            ?? throw new InvalidOperationException("The owned PostgreSQL connection is required.");
        var provider = new PostgreSQLOASIS(connectionString);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var captured = await provider.CaptureStorageIdentityAsync();
        Assert.IsFalse(captured.IsError, captured.Message);
        var identity = captured.Result;
        Assert.IsNotNull(identity);
        var secondCapture = await provider.CaptureStorageIdentityAsync();
        Assert.IsFalse(secondCapture.IsError, secondCapture.Message);
        Assert.AreEqual(identity.BindingFingerprint, secondCapture.Result.BindingFingerprint);

        var row = new Holon { Id = Guid.NewGuid(), Name = "owned PostgreSQL replica", IsActive = true,
            IsPublic = false, Version = 1, VersionId = Guid.NewGuid(), CreatedByAvatarId = Guid.NewGuid() };
        CosmicConcurrency.SetProviderRevisionId(row, ProviderType.MongoDBOASIS, Guid.NewGuid());
        var intent = new CommittedHolonReplicaRequest(Guid.NewGuid(), "owned-mongo",
            ProviderType.MongoDBOASIS, row.CreatedByAvatarId, ConditionalHolonOperation.Save,
            new[] { row }, saveChildren: false);
        var wrong = new CosmicStorageIdentity(identity.Authority, identity.EndpointFingerprint, Guid.NewGuid());
        var rejected = await provider.ApplyBoundCommittedHolonReplicaAsync(intent, wrong);
        Assert.AreEqual("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH", rejected.ErrorCode);
        Assert.AreEqual(0L, await CountReplicaRows(connectionString, row.Id, intent.OperationId));
        var absent = await provider.ReadCommittedHolonReplicaReceiptAsync(
            new CommittedHolonReplicaReceiptReadRequest(intent, identity));
        Assert.IsFalse(absent.IsError, absent.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, absent.Result.ReceiptState);

        var applied = await provider.ApplyBoundCommittedHolonReplicaAsync(intent, identity);
        Assert.IsFalse(applied.IsError, applied.Message + " " + applied.Exception);
        var replay = await provider.ApplyBoundCommittedHolonReplicaAsync(intent, identity);
        Assert.IsFalse(replay.IsError, replay.Message);
        var first = applied.Result.Single();
        var repeated = replay.Result.Single();
        Assert.AreEqual(row.Id, repeated.Id);
        Assert.AreEqual(row.CreatedByAvatarId, repeated.CreatedByAvatarId);
        Assert.AreEqual(row.VersionId, repeated.VersionId);
        Assert.IsFalse(repeated.IsPublic);
        var firstRevision = CosmicConcurrency.GetProviderRevisionId(first, ProviderType.PostgreSQLOASIS);
        Assert.IsNotNull(firstRevision);
        Assert.AreEqual(firstRevision, CosmicConcurrency.GetProviderRevisionId(repeated, ProviderType.PostgreSQLOASIS));

        var receipt = await provider.ReadCommittedHolonReplicaReceiptAsync(
            new CommittedHolonReplicaReceiptReadRequest(intent, identity));
        Assert.IsFalse(receipt.IsError, receipt.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, receipt.Result.ReceiptState);
        var wrongReceipt = await provider.ReadCommittedHolonReplicaReceiptAsync(
            new CommittedHolonReplicaReceiptReadRequest(intent, wrong));
        Assert.AreEqual("COSMIC_REPLICA_RECEIPT_STORAGE_MISMATCH", wrongReceipt.ErrorCode);
        Assert.AreEqual(3L, await CountReplicaRows(connectionString, row.Id, intent.OperationId));
        var successor = new Holon { Id = row.Id, Name = "updated PostgreSQL replica", IsActive = true,
            IsPublic = false, Version = 2, VersionId = Guid.NewGuid(), PreviousVersionId = Guid.NewGuid(),
            CreatedByAvatarId = row.CreatedByAvatarId };
        CosmicConcurrency.SetProviderRevisionId(successor, intent.SourceAuthority, Guid.NewGuid());
        CommittedHolonReplicaRequest Next(ConditionalHolonOperation operation, Holon snapshot)
            => new(Guid.NewGuid(), intent.SourceId, intent.SourceAuthority, intent.ActorId,
                operation, new[] { snapshot }, saveChildren: false);

        var divergent = Next(ConditionalHolonOperation.Save, successor);
        var rejectedSuccessor = await provider.ApplyBoundCommittedHolonReplicaAsync(divergent, identity);
        Assert.AreEqual("COSMIC_REPLICA_LINEAGE_CONFLICT", rejectedSuccessor.ErrorCode);
        var divergentReceipt = await provider.ReadCommittedHolonReplicaReceiptAsync(
            new CommittedHolonReplicaReceiptReadRequest(divergent, identity));
        Assert.IsFalse(divergentReceipt.IsError, divergentReceipt.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, divergentReceipt.Result.ReceiptState);
        Assert.AreEqual(row.VersionId, (await provider.LoadHolonAsync(row.Id, loadChildren: false)).Result?.VersionId);

        successor.PreviousVersionId = row.VersionId;
        var advanced = await provider.ApplyBoundCommittedHolonReplicaAsync(
            Next(ConditionalHolonOperation.Save, successor), identity);
        Assert.IsFalse(advanced.IsError, advanced.Message + " " + advanced.Exception);
        Assert.AreEqual(successor.VersionId, (await provider.LoadHolonAsync(row.Id, loadChildren: false)).Result?.VersionId);

        var tombstone = new Holon { Id = row.Id, Name = successor.Name, IsActive = false, IsPublic = false,
            Version = 3, VersionId = Guid.NewGuid(), PreviousVersionId = successor.VersionId,
            CreatedByAvatarId = row.CreatedByAvatarId, DeletedByAvatarId = intent.ActorId, DeletedDate = DateTime.UtcNow };
        CosmicConcurrency.SetProviderRevisionId(tombstone, intent.SourceAuthority, Guid.NewGuid());
        var deletion = Next(ConditionalHolonOperation.HardDelete, tombstone);
        var deleted = await provider.ApplyBoundCommittedHolonReplicaAsync(deletion, identity);
        Assert.IsTrue(!deleted.IsError && deleted.IsDeleted, deleted.Message + " " + deleted.Exception);
        Assert.AreEqual(2L, await CountReplicaRows(connectionString, row.Id, deletion.OperationId));
        var deleteReceipt = await provider.ReadCommittedHolonReplicaReceiptAsync(
            new CommittedHolonReplicaReceiptReadRequest(deletion, identity));
        Assert.IsFalse(deleteReceipt.IsError, deleteReceipt.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, deleteReceipt.Result.ReceiptState);
        Console.WriteLine("POSTGRES_BOUND_REPLICA_PASS");
    }

    private static async Task<long> CountReplicaRows(string connectionString, Guid id, Guid operation)
    {
        const string sql = """
            SELECT (SELECT count(*) FROM oasis_holons WHERE id=@id)
                 + (SELECT count(*) FROM oasis_replica_heads WHERE id=@id)
                 + (SELECT count(*) FROM oasis_replica_receipts WHERE operation_id=@operation);
            """;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("operation", operation);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
