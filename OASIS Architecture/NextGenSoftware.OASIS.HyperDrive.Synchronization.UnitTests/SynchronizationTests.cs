using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.HyperDrive.Synchronization.UnitTests
{
    /// <summary>Avatar preference validation and the local replication coordinator's drain rules. Signed: Tess (Claude).</summary>
    [TestClass]
    public class SynchronizationTests
    {
        [TestMethod]
        public void DefaultPreferences_AreValidAndSerialiseEveryField()
        {
            HyperDriveAvatarPreferences prefs = new HyperDriveAvatarPreferences();
            Assert.IsTrue(HyperDriveAvatarPreferencesSettings.TryValidate(prefs, out string code, out string message));
            Assert.IsNull(code);
            Assert.IsNull(message);

            Dictionary<string, object> map = HyperDriveAvatarPreferencesSettings.ToDictionary(prefs);
            Assert.AreEqual(18, map.Count);
            Assert.AreEqual(1f, map["masterVolume"]);
            Assert.AreEqual("CTRL+H", map["keyReturnToHub"]);

            prefs.ViewPresets = null;
            Assert.AreEqual(0, ((HyperDriveViewPreset[])HyperDriveAvatarPreferencesSettings.ToDictionary(prefs)["viewPresets"]).Length);
            Assert.ThrowsException<ArgumentNullException>(() => HyperDriveAvatarPreferencesSettings.ToDictionary(null));
        }

        [DataTestMethod]
        [DataRow("null", "COMMAND_PAYLOAD_INVALID")]
        [DataRow("volume-high", "PREFERENCES_INVALID_VOLUME")]
        [DataRow("volume-nan", "PREFERENCES_INVALID_VOLUME")]
        [DataRow("voice-negative", "PREFERENCES_INVALID_VOLUME")]
        [DataRow("toasts-zero", "PREFERENCES_INVALID_UI")]
        [DataRow("toasts-21", "PREFERENCES_INVALID_UI")]
        [DataRow("toast-duration", "PREFERENCES_INVALID_UI")]
        [DataRow("font-infinite", "PREFERENCES_INVALID_UI")]
        [DataRow("no-preset", "PREFERENCES_INVALID_DISPLAY")]
        [DataRow("no-resolution", "PREFERENCES_INVALID_DISPLAY")]
        public void InvalidPreferences_ReportTheirCode(string change, string expected)
        {
            HyperDriveAvatarPreferences p = change == "null" ? null : new HyperDriveAvatarPreferences();
            switch (change)
            {
                case "volume-high": p.MusicVolume = 1.01f; break;
                case "volume-nan": p.MasterVolume = float.NaN; break;
                case "voice-negative": p.VoiceVolume = -0.1f; break;
                case "toasts-zero": p.ToastMaxVisible = 0; break;
                case "toasts-21": p.ToastMaxVisible = 21; break;
                case "toast-duration": p.ToastDurationSeconds = 0.2f; break;
                case "font-infinite": p.UiFontScale = float.PositiveInfinity; break;
                case "no-preset": p.GraphicsPreset = " "; break;
                case "no-resolution": p.Resolution = null; break;
            }
            Assert.IsFalse(HyperDriveAvatarPreferencesSettings.TryValidate(p, out string code, out string message));
            Assert.AreEqual(expected, code);
            Assert.IsFalse(string.IsNullOrEmpty(message));
        }

        [TestMethod]
        public void PreferenceBoundaries_AreInclusive()
        {
            HyperDriveAvatarPreferences p = new HyperDriveAvatarPreferences
            {
                MasterVolume = 0, MusicVolume = 1, ToastMaxVisible = 20, ToastDurationSeconds = 30, UiFontScale = 0.5f
            };
            Assert.IsTrue(HyperDriveAvatarPreferencesSettings.TryValidate(p, out _, out _));
        }

        private static SyncOperation Op() => new SyncOperation { OperationId = Guid.NewGuid(), EntityType = "Holon" };

        [TestMethod]
        public async Task Run_AppliesAndAcknowledgesUpToTheLimit()
        {
            Outbox outbox = new Outbox(Op(), Op(), Op());
            Target target = new Target();

            var run = await new HyperDriveLocalReplicationCoordinator(outbox, target).RunOnceAsync(2, CancellationToken.None);

            Assert.IsFalse(run.IsError, run.Message);
            Assert.AreEqual("edge-1", run.Result.TargetId);
            Assert.AreEqual(2, run.Result.Attempted);
            Assert.AreEqual(2, run.Result.Completed);
            Assert.AreEqual(1, run.Result.Remaining);
            CollectionAssert.AreEqual(target.Applied, outbox.Completed);
        }

        [TestMethod]
        public async Task RejectedOperation_IsRecordedAndStopsTheRun()
        {
            SyncOperation bad = Op();
            Outbox outbox = new Outbox(Op(), bad, Op());
            Target target = new Target { Reject = bad.OperationId };

            var run = await new HyperDriveLocalReplicationCoordinator(outbox, target).RunOnceAsync(10, CancellationToken.None);

            Assert.IsTrue(run.IsError);
            Assert.AreEqual("REJECTED", run.ErrorCode);
            Assert.AreEqual(2, run.Result.Attempted);
            Assert.AreEqual(1, run.Result.Completed);
            Assert.AreEqual((bad.OperationId, "REJECTED"), outbox.Failures.Single());
        }

        [TestMethod]
        public async Task TargetException_IsRecordedAsATargetFailure()
        {
            SyncOperation bad = Op();
            var run = await new HyperDriveLocalReplicationCoordinator(new Outbox(bad), new Target { Throw = true }).RunOnceAsync(1, CancellationToken.None);
            Assert.AreEqual("LOCAL_REPLICATION_TARGET_EXCEPTION", run.ErrorCode);
            Assert.AreEqual("boom", run.Message);
        }

        [TestMethod]
        public async Task Cancellation_FromTheTargetPropagates()
        {
            await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
                new HyperDriveLocalReplicationCoordinator(new Outbox(Op()), new Target { Cancel = true }).RunOnceAsync(1, CancellationToken.None));
        }

        [DataTestMethod]
        [DataRow("read", "LOCAL_REPLICATION_READ_FAILED")]
        [DataRow("ack", "LOCAL_REPLICATION_ACK_FAILED")]
        [DataRow("count", "LOCAL_REPLICATION_COUNT_FAILED")]
        [DataRow("record", "LOCAL_REPLICATION_FAILURE_RECORD_FAILED")]
        public async Task OutboxFailures_StopWithTheirCode(string failing, string expected)
        {
            SyncOperation op = Op();
            Outbox outbox = new Outbox(op) { Failing = failing };
            Target target = new Target { Reject = failing == "record" ? op.OperationId : Guid.Empty };

            var run = await new HyperDriveLocalReplicationCoordinator(outbox, target).RunOnceAsync(1, CancellationToken.None);

            Assert.IsTrue(run.IsError);
            Assert.AreEqual(expected, run.ErrorCode);
            Assert.AreEqual("edge-1", run.Result.TargetId);
        }

        [TestMethod]
        public void Constructor_AndLimit_AreValidated()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new HyperDriveLocalReplicationCoordinator(null, new Target()));
            Assert.ThrowsException<ArgumentNullException>(() => new HyperDriveLocalReplicationCoordinator(new Outbox(), null));
            Assert.ThrowsException<ArgumentException>(() => new HyperDriveLocalReplicationCoordinator(new Outbox(), new Target { Id = " " }));
            Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() =>
                new HyperDriveLocalReplicationCoordinator(new Outbox(), new Target()).RunOnceAsync(0, CancellationToken.None)).Wait();
        }

        /// <summary>An in-memory durable queue implementing the outbox contract.</summary>
        private sealed class Outbox : IHyperDriveLocalReplicationOutbox
        {
            private readonly List<SyncOperation> _pending;
            public List<Guid> Completed { get; } = new List<Guid>();
            public List<(Guid, string)> Failures { get; } = new List<(Guid, string)>();
            public string Failing { get; set; }

            public Outbox(params SyncOperation[] pending) => _pending = pending.ToList();

            private static OASISResult<T> Fail<T>() => new OASISResult<T> { IsError = true };

            public Task<OASISResult<IReadOnlyList<SyncOperation>>> ReadPendingLocalReplicationsAsync(string targetId, int maximumCount, CancellationToken cancellationToken) =>
                Task.FromResult(Failing == "read" ? null : new OASISResult<IReadOnlyList<SyncOperation>>(_pending.Take(maximumCount).ToList()));

            public Task<OASISResult<bool>> CompleteLocalReplicationAsync(string targetId, Guid operationId, CancellationToken cancellationToken)
            {
                if (Failing == "ack") return Task.FromResult(Fail<bool>());
                Completed.Add(operationId);
                _pending.RemoveAll(o => o.OperationId == operationId);
                return Task.FromResult(new OASISResult<bool>(true));
            }

            public Task<OASISResult<bool>> RecordLocalReplicationFailureAsync(string targetId, Guid operationId, string errorCode, string errorMessage, CancellationToken cancellationToken)
            {
                if (Failing == "record") return Task.FromResult(new OASISResult<bool>(false));
                Failures.Add((operationId, errorCode));
                return Task.FromResult(new OASISResult<bool>(true));
            }

            public Task<OASISResult<long>> GetPendingLocalReplicationCountAsync(string targetId, CancellationToken cancellationToken) =>
                Task.FromResult(Failing == "count" ? Fail<long>() : new OASISResult<long>(_pending.Count));
        }

        /// <summary>An in-memory projection target implementing the target contract.</summary>
        private sealed class Target : IHyperDriveLocalReplicationTarget
        {
            public string Id { get; set; } = "edge-1";
            public Guid Reject { get; set; }
            public bool Throw { get; set; }
            public bool Cancel { get; set; }
            public List<Guid> Applied { get; } = new List<Guid>();
            public string LocalReplicationTargetId => Id;

            public Task<OASISResult<bool>> ApplyLocalMutationAsync(SyncOperation operation, CancellationToken cancellationToken)
            {
                if (Cancel) throw new OperationCanceledException();
                if (Throw) throw new InvalidOperationException("boom");
                if (operation.OperationId == Reject)
                    return Task.FromResult(new OASISResult<bool> { IsError = true, ErrorCode = "REJECTED", Message = "rejected" });
                Applied.Add(operation.OperationId);
                return Task.FromResult(new OASISResult<bool>(true));
            }
        }
    }
}
