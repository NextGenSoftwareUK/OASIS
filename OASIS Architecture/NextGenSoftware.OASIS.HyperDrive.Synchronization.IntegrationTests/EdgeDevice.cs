using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;

namespace OASIS.TestSupport
{
    /// <summary>One device: the shipping Edge SQLite store on disk and the shipping coordinator. Signed: Tess (Claude).</summary>
    public sealed class EdgeDevice : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "oasis-sync-" + Guid.NewGuid().ToString("N"));

        public EdgeDevice(Guid avatarId, IHyperDriveSyncTransport transport,
            IEdgeSQLiteTransactionFaultInjector faults = null, params string[] replicationTargets)
        {
            Directory.CreateDirectory(_folder);
            AvatarId = avatarId;
            Store = new EdgeSQLiteSyncStateStore(Path.Combine(_folder, "edge.db"), faults, replicationTargets);
            Coordinator = new HyperDriveSyncCoordinator(DeviceId, avatarId, Store, transport);
        }

        public Guid DeviceId { get; } = Guid.NewGuid();
        public Guid AvatarId { get; }
        public EdgeSQLiteSyncStateStore Store { get; }
        public HyperDriveSyncCoordinator Coordinator { get; }

        public async Task<Guid> WriteAsync(Guid entityId, Guid baseVersionId, string json,
            SyncOperationKind kind = SyncOperationKind.Upsert)
        {
            var version = Guid.NewGuid();
            var written = await Store.ApplyLocalMutationAsync(new EdgeLocalMutation
            {
                OperationId = Guid.NewGuid(), DeviceId = DeviceId, AvatarId = AvatarId, EntityId = entityId,
                EntityType = "note", Kind = kind, BaseVersionId = baseVersionId, LocalVersionId = version,
                PayloadJson = json, CreatedUtc = DateTime.UtcNow
            }, CancellationToken.None);
            if (written.IsError) throw new InvalidOperationException(written.Message);
            return version;
        }

        public async Task<EdgeStoredEntity> ReadAsync(Guid entityId) =>
            (await Store.LoadEntityAsync("note", entityId, CancellationToken.None)).Result;

        public async Task<int> PendingAsync() =>
            (int)(await Store.GetPendingOperationCountAsync(CancellationToken.None)).Result;

        public void Dispose()
        {
            Store.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }
    }
}
