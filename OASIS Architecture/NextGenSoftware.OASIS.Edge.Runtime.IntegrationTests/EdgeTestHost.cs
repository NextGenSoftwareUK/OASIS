using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.Runtime;

namespace OASIS.TestSupport
{
    /// <summary>A throwaway folder holding one device database. Signed: Tess (Claude).</summary>
    public sealed class DeviceFolder : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "oasis-edge-" + Guid.NewGuid().ToString("N"));
        public DeviceFolder() => Directory.CreateDirectory(_folder);

        public EdgeRuntimeOptions Options(Guid avatarId) => new EdgeRuntimeOptions
        {
            DeviceId = Guid.NewGuid(), AvatarId = avatarId, DatabasePath = Path.Combine(_folder, "edge.db"),
            HostedServiceRecoveryInterval = TimeSpan.FromMilliseconds(100),
            MaximumHostedServiceRecoveryInterval = TimeSpan.FromMilliseconds(200)
        };

        public void Dispose()
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }
    }

    public sealed class SwitchableConnectivity : IEdgeConnectivityMonitor
    {
        public SwitchableConnectivity(bool isOnline) => IsOnline = isOnline;
        public bool IsOnline { get; private set; }
        public event EventHandler<EdgeConnectivityChangedEventArgs> ConnectivityChanged;

        public void Set(bool isOnline)
        {
            IsOnline = isOnline;
            ConnectivityChanged?.Invoke(this, new EdgeConnectivityChangedEventArgs(isOnline));
        }
    }

    /// <summary>Holds the grant for the life of the process; platform keystores are tested on their platforms.</summary>
    public sealed class ProcessSessionStore : IEdgeSecureSessionStore
    {
        private HyperDriveOfflineSessionGrant _grant;

        public Task<OASISResult<bool>> SaveAsync(HyperDriveOfflineSessionGrant grant, CancellationToken cancellationToken)
        {
            _grant = grant;
            return Task.FromResult(new OASISResult<bool>(true));
        }

        public Task<OASISResult<HyperDriveOfflineSessionGrant>> LoadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new OASISResult<HyperDriveOfflineSessionGrant>(_grant));

        public Task<OASISResult<bool>> DeleteAsync(CancellationToken cancellationToken)
        {
            _grant = null;
            return Task.FromResult(new OASISResult<bool>(true));
        }
    }

    public static class EdgeTestData
    {
        public static JsonElement Json(string json)
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }

        public static EdgeEntityWriteRequest<JsonElement> Note(Guid entityId, string json) =>
            new EdgeEntityWriteRequest<JsonElement>
            {
                OperationId = Guid.NewGuid(), EntityId = entityId, EntityType = "note",
                VersionId = Guid.NewGuid(), Entity = Json(json), CreatedUtc = DateTime.UtcNow
            };

        public static async Task WaitForAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!condition())
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("The expected state was not reached.");
                await Task.Delay(50);
            }
        }
    }
}
