using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class LitestreamBoundReplicaNativeTests
{
    private static string State => Environment.GetEnvironmentVariable("OASIS_LITESTREAM_BOUND_STATE")
        ?? throw new InvalidOperationException("The owned Litestream primary and sidecar are required.");

    private static string DatabaseFile => (Environment.GetEnvironmentVariable("OASIS_LITESTREAM_BOUND_DATABASE")
        ?? throw new InvalidOperationException("The Development DNA database name is required.")) + ".db";

    [TestMethod]
    public async Task WriteBoundPrivateRecordDuringReplication()
    {
        var provider = new LitestreamOASIS(Path.Combine(State, "primary", DatabaseFile));
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var captured = await provider.CaptureStorageIdentityAsync();
        Assert.IsFalse(captured.IsError, captured.Message);
        var binding = captured.Result;
        Assert.IsNotNull(binding);
        var row = new Holon { Id = Guid.NewGuid(), CreatedByAvatarId = Guid.NewGuid(),
            Name = "owned Litestream private replica", IsPublic = false, IsActive = true,
            Version = 1, VersionId = Guid.NewGuid() };
        CosmicConcurrency.SetProviderRevisionId(row, ProviderType.MongoDBOASIS, Guid.NewGuid());
        var intent = new CommittedHolonReplicaRequest(Guid.NewGuid(), "owned-litestream",
            ProviderType.MongoDBOASIS, row.CreatedByAvatarId, ConditionalHolonOperation.Save,
            new[] { row }, saveChildren: false);
        var wrong = new CosmicStorageIdentity(binding.Authority, binding.EndpointFingerprint, Guid.NewGuid());
        Assert.AreEqual("COSMIC_REPLICA_STORAGE_BINDING_MISMATCH",
            (await provider.ApplyBoundCommittedHolonReplicaAsync(intent, wrong)).ErrorCode);
        var request = new CommittedHolonReplicaReceiptReadRequest(intent, binding);
        var absent = await provider.ReadCommittedHolonReplicaReceiptAsync(request);
        Assert.IsFalse(absent.IsError, absent.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Absent, absent.Result.ReceiptState);

        var saved = await provider.ApplyBoundCommittedHolonReplicaAsync(intent, binding);
        Assert.IsFalse(saved.IsError, saved.Message + " " + saved.Exception);
        var replay = await provider.ApplyBoundCommittedHolonReplicaAsync(intent, binding);
        Assert.IsFalse(replay.IsError, replay.Message);
        var revision = CosmicConcurrency.GetProviderRevisionId(saved.Result.Single(), ProviderType.LitestreamOASIS);
        Assert.IsNotNull(revision);
        Assert.AreEqual(revision, CosmicConcurrency.GetProviderRevisionId(replay.Result.Single(), ProviderType.LitestreamOASIS));
        var receipt = await provider.ReadCommittedHolonReplicaReceiptAsync(request);
        Assert.IsFalse(receipt.IsError, receipt.Message);
        Assert.AreEqual(ConditionalHolonReceiptState.Committed, receipt.Result.ReceiptState);
        var current = (await provider.LoadHolonAsync(row.Id, loadChildren: false)).Result;
        Assert.IsNotNull(current);
        Assert.AreEqual(row.CreatedByAvatarId, current.CreatedByAvatarId);
        Assert.IsFalse(current.IsPublic);

        await File.WriteAllTextAsync(Path.Combine(State, "bound-replica.json"), JsonSerializer.Serialize(new Probe(
            row.Id, row.CreatedByAvatarId, row.VersionId, row.Name, intent.OperationId, binding.StoreId, binding.BindingFingerprint)));
    }

    [TestMethod]
    public async Task RestoredDatabaseRetainsExactPrivateRecordAndReceipt()
    {
        var probe = JsonSerializer.Deserialize<Probe>(await File.ReadAllTextAsync(Path.Combine(State, "bound-replica.json")));
        Assert.IsNotNull(probe);
        var restored = Path.Combine(State, "restored", DatabaseFile);
        Assert.IsTrue(File.Exists(restored));
        var provider = new LitestreamOASIS(restored);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var read = await provider.LoadHolonAsync(probe.Id, loadChildren: false);
        Assert.IsFalse(read.IsError, read.Message);
        Assert.AreEqual(probe.Owner, read.Result.CreatedByAvatarId);
        Assert.AreEqual(probe.Version, read.Result.VersionId);
        Assert.AreEqual(probe.Name, read.Result.Name);
        Assert.IsFalse(read.Result.IsPublic);

        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = restored, Mode = SqliteOpenMode.ReadOnly }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT (SELECT store_id FROM oasis_replica_storage_identity WHERE slot=1),
                   (SELECT count(*) FROM oasis_replica_heads WHERE id=@id AND hard_deleted=0),
                   (SELECT count(*) FROM oasis_replica_receipts WHERE operation_id=@operation);
            """;
        command.Parameters.AddWithValue("@id", probe.Id.ToString("D"));
        command.Parameters.AddWithValue("@operation", probe.Operation.ToString("D"));
        await using var rows = await command.ExecuteReaderAsync();
        Assert.IsTrue(await rows.ReadAsync());
        Assert.AreEqual(probe.Store, rows.GetString(0));
        Assert.AreEqual(1L, rows.GetInt64(1));
        Assert.AreEqual(1L, rows.GetInt64(2));
        await rows.DisposeAsync();
        await connection.CloseAsync();
        var rebound = await provider.CaptureStorageIdentityAsync();
        Assert.IsFalse(rebound.IsError, rebound.Message);
        Assert.AreEqual(probe.Store, rebound.Result.StoreId);
        Assert.AreNotEqual(probe.OriginalBinding, rebound.Result.BindingFingerprint);
    }

    private sealed record Probe(Guid Id, Guid Owner, Guid Version, string Name, Guid Operation,
        string Store, string OriginalBinding);
}
