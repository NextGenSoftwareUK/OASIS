using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.HyperDrive.Synchronization.IntegrationTests
{
    /// <summary>Real SQLite devices syncing over real HTTP. Signed: Tess (Claude).</summary>
    [TestClass]
    public sealed class SyncOverHttpTests
    {
        private static async Task<SyncCycleResult> SyncAsync(EdgeDevice device, int maximumRemoteChanges = 100)
        {
            var cycle = await device.Coordinator.SynchronizeOnceAsync(100, maximumRemoteChanges);
            Assert.IsFalse(cycle.IsError, cycle.ErrorCode + " " + cycle.Message);
            return cycle.Result;
        }

        [TestMethod]
        public async Task ASecondDeviceReceivesUpsertsAndThenTheDelete()
        {
            using var server = new LoopbackHostedSyncServer();
            using var first = new EdgeDevice(server.AvatarId, server.CreateTransport());
            using var second = new EdgeDevice(server.AvatarId, server.CreateTransport());
            var id = Guid.NewGuid();

            var version = await first.WriteAsync(id, Guid.Empty, "{\"text\":\"one\"}");
            Assert.AreEqual(1, (await SyncAsync(first)).AcceptedOperationCount);
            await SyncAsync(second);
            Assert.AreEqual("{\"text\":\"one\"}", (await second.ReadAsync(id)).PayloadJson);

            await first.WriteAsync(id, version, null, SyncOperationKind.Delete);
            await SyncAsync(first);
            await SyncAsync(second);
            Assert.IsTrue((await second.ReadAsync(id)).IsDeleted);
            Assert.AreEqual(0, await first.PendingAsync());
        }

        [TestMethod]
        public async Task AnUnreachableHostKeepsTheOutbox()
        {
            var http = new HttpClient { BaseAddress = LoopbackHostedSyncServer.DeadAddress() };
            using var device = new EdgeDevice(Guid.NewGuid(), new HttpHyperDriveSyncTransport(http));
            await device.WriteAsync(Guid.NewGuid(), Guid.Empty, "{}");

            var cycle = await device.Coordinator.SynchronizeOnceAsync();

            Assert.AreEqual("HYPERDRIVE_NETWORK_UNAVAILABLE", cycle.ErrorCode);
            Assert.AreEqual(1, await device.PendingAsync());
        }

        [TestMethod]
        public async Task AnUnavailableHostKeepsTheOutboxUntilItReturns()
        {
            using var server = new LoopbackHostedSyncServer { Unavailable = true };
            using var device = new EdgeDevice(server.AvatarId, server.CreateTransport());
            await device.WriteAsync(Guid.NewGuid(), Guid.Empty, "{}");

            Assert.AreEqual("HYPERDRIVE_REMOTE_UNAVAILABLE", (await device.Coordinator.SynchronizeOnceAsync()).ErrorCode);
            Assert.AreEqual(1, await device.PendingAsync());

            server.Unavailable = false;
            Assert.AreEqual(1, (await SyncAsync(device)).AcceptedOperationCount);
            Assert.AreEqual(0, await device.PendingAsync());
        }

        [TestMethod]
        public async Task ConcurrentEditsBecomeAConflictAndTheServerVersionArrives()
        {
            using var server = new LoopbackHostedSyncServer();
            using var first = new EdgeDevice(server.AvatarId, server.CreateTransport());
            using var second = new EdgeDevice(server.AvatarId, server.CreateTransport());
            var id = Guid.NewGuid();
            var version = await first.WriteAsync(id, Guid.Empty, "{\"n\":1}");
            await SyncAsync(first);
            await SyncAsync(second);

            var winner = await first.WriteAsync(id, version, "{\"n\":2}");
            await second.WriteAsync(id, version, "{\"n\":3}");
            await SyncAsync(first);
            var cycle = await SyncAsync(second);

            Assert.AreEqual(1, cycle.ConflictCount);
            Assert.AreEqual(winner, (await second.ReadAsync(id)).VersionId);
            var conflicts = await second.Store.ReadUnresolvedConflictsAsync(CancellationToken.None);
            Assert.AreEqual(1, conflicts.Result.Count);
        }

        [TestMethod]
        public async Task TwoOfflineEditsOfOneEntitySyncTogether()
        {
            using var server = new LoopbackHostedSyncServer();
            using var device = new EdgeDevice(server.AvatarId, server.CreateTransport());
            var id = Guid.NewGuid();
            var first = await device.WriteAsync(id, Guid.Empty, "{\"n\":1}");
            var second = await device.WriteAsync(id, first, "{\"n\":2}");

            var cycle = await SyncAsync(device);

            Assert.AreEqual(2, cycle.AcceptedOperationCount);
            Assert.AreEqual(second, (await device.ReadAsync(id)).VersionId);
            Assert.AreEqual(0, await device.PendingAsync());
        }

        [TestMethod]
        public async Task AConflictBehindSeveralServerVersionsStillDeliversThemAll()
        {
            using var server = new LoopbackHostedSyncServer();
            using var first = new EdgeDevice(server.AvatarId, server.CreateTransport());
            using var second = new EdgeDevice(server.AvatarId, server.CreateTransport());
            var id = Guid.NewGuid();
            var version = await first.WriteAsync(id, Guid.Empty, "{\"n\":1}");
            await SyncAsync(first);
            await SyncAsync(second);

            var next = await first.WriteAsync(id, version, "{\"n\":2}");
            var winner = await first.WriteAsync(id, next, "{\"n\":3}");
            await second.WriteAsync(id, version, "{\"n\":4}");
            await SyncAsync(first);
            var cycle = await SyncAsync(second);

            Assert.AreEqual(1, cycle.ConflictCount);
            Assert.AreEqual(winner, (await second.ReadAsync(id)).VersionId);
        }

        private sealed class FailOnce : IEdgeSQLiteTransactionFaultInjector
        {
            private int _failed;
            public Task OnBoundaryAsync(EdgeSQLiteTransactionBoundary boundary, CancellationToken cancellationToken)
            {
                if (boundary == EdgeSQLiteTransactionBoundary.ExchangeCheckpointWrittenBeforeCommit &&
                    Interlocked.Exchange(ref _failed, 1) == 0)
                    throw new InvalidOperationException("Simulated crash before commit.");
                return Task.CompletedTask;
            }
        }

        [TestMethod]
        public async Task ACrashBeforeCommitReplaysWithoutDuplicatingTheWrite()
        {
            using var server = new LoopbackHostedSyncServer();
            using var device = new EdgeDevice(server.AvatarId, server.CreateTransport(), new FailOnce());
            await device.WriteAsync(Guid.NewGuid(), Guid.Empty, "{}");

            Assert.IsTrue((await device.Coordinator.SynchronizeOnceAsync()).IsError);
            Assert.AreEqual(1, await device.PendingAsync());

            Assert.AreEqual(1, (await SyncAsync(device)).AcceptedOperationCount);
            Assert.AreEqual(1, server.Feed.ChangeCount);
            Assert.AreEqual(0, await device.PendingAsync());
        }

        [TestMethod]
        public async Task RemoteChangesArriveInPages()
        {
            using var server = new LoopbackHostedSyncServer();
            using var first = new EdgeDevice(server.AvatarId, server.CreateTransport());
            using var second = new EdgeDevice(server.AvatarId, server.CreateTransport());
            var ids = new List<Guid> { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
            foreach (var id in ids) await first.WriteAsync(id, Guid.Empty, "{}");
            await SyncAsync(first);

            var page = await SyncAsync(second, 2);
            Assert.IsTrue(page.HasMoreRemoteChanges);
            Assert.AreEqual(2, page.AppliedRemoteChangeCount);
            Assert.IsFalse((await SyncAsync(second, 2)).HasMoreRemoteChanges);
            foreach (var id in ids) Assert.IsNotNull(await second.ReadAsync(id));
        }

        [TestMethod]
        public async Task ADeviceIdentityCanBeBoundToTheAvatar()
        {
            using var server = new LoopbackHostedSyncServer();
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var publicKey = key.ExportSubjectPublicKeyInfo();
            var deviceId = Guid.NewGuid();
            var nodeId = HyperDrivePeerBindingProof.DeriveNodeId(publicKey);
            var message = HyperDrivePeerBindingProof.BuildMessage(server.AvatarId, deviceId, nodeId);
            var signature = key.SignData(System.Text.Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256);

            var bound = await server.CreateTransport().BindPeerAsync(new BindHyperDrivePeerRequest
            {
                DeviceId = deviceId, NodeId = nodeId, PublicKey = Convert.ToBase64String(publicKey),
                Signature = Convert.ToBase64String(signature)
            }, CancellationToken.None);

            Assert.IsFalse(bound.IsError, bound.Message);
            Assert.AreEqual(nodeId, server.BoundNodeId);
        }

        [TestMethod]
        public async Task AnOfflineGrantVerifiesAgainstTheHostKeyOnly()
        {
            using var server = new LoopbackHostedSyncServer();
            using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

            var issued = await server.CreateTransport().IssueOfflineSessionGrantAsync(
                new IssueHyperDriveOfflineSessionGrantRequest
                {
                    DeviceId = Guid.NewGuid(), RequestedScopes = new[] { "read", "write" }, RequestedLifetimeMinutes = 30
                }, CancellationToken.None);

            Assert.IsFalse(issued.IsError, issued.Message);
            Assert.IsTrue(HyperDriveOfflineSessionGrantProof.Verify(issued.Result, server.HostPublicKey));
            Assert.IsFalse(HyperDriveOfflineSessionGrantProof.Verify(issued.Result, other.ExportSubjectPublicKeyInfo()));
        }

        private sealed class SecondStore : IHyperDriveLocalReplicationTarget
        {
            private readonly EdgeSQLiteSyncStateStore _store;
            public SecondStore(EdgeSQLiteSyncStateStore store) => _store = store;
            public string LocalReplicationTargetId => "backup";

            public Task<OASISResult<bool>> ApplyLocalMutationAsync(SyncOperation operation, CancellationToken cancellationToken) =>
                _store.ApplyReplicatedMutationAsync(new HostedSyncFanOutItem
                {
                    OperationId = operation.OperationId, AvatarId = operation.AvatarId, EntityId = operation.EntityId,
                    EntityType = operation.EntityType, Kind = operation.Kind, VersionId = operation.VersionId,
                    PayloadJson = operation.PayloadJson
                }, cancellationToken);
        }

        [TestMethod]
        public async Task TheLocalOutboxDrainsIntoASecondRealStore()
        {
            using var server = new LoopbackHostedSyncServer();
            using var source = new EdgeDevice(server.AvatarId, server.CreateTransport(), null, "backup");
            using var backup = new EdgeDevice(server.AvatarId, server.CreateTransport());
            var id = Guid.NewGuid();
            var version = await source.WriteAsync(id, Guid.Empty, "{\"n\":1}");

            var run = await new HyperDriveLocalReplicationCoordinator(source.Store, new SecondStore(backup.Store))
                .RunOnceAsync(10, CancellationToken.None);

            Assert.IsFalse(run.IsError, run.Message);
            Assert.AreEqual(1, run.Result.Completed);
            Assert.AreEqual(0, run.Result.Remaining);
            Assert.AreEqual(version, (await backup.ReadAsync(id)).VersionId);
        }
    }
}
