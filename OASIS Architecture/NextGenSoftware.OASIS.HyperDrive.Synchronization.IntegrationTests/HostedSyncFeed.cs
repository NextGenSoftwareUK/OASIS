using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;

namespace OASIS.TestSupport
{
    /// <summary>
    /// The exchange rules of the hosted MongoDB sync store, held in memory: optimistic base-version check, replay by
    /// operation id, and one ordered change feed that also returns a device its own changes. Signed: Tess (Claude).
    /// </summary>
    public sealed class HostedSyncFeed
    {
        private readonly object _gate = new object();
        private readonly Dictionary<Guid, Guid> _versions = new Dictionary<Guid, Guid>();
        private readonly Dictionary<Guid, SyncOperationResult> _results = new Dictionary<Guid, SyncOperationResult>();
        private readonly List<SyncRemoteChange> _changes = new List<SyncRemoteChange>();

        public int ChangeCount { get { lock (_gate) return _changes.Count; } }

        public SyncExchangeResponse Exchange(SyncExchangeRequest request)
        {
            lock (_gate)
            {
                var results = new List<SyncOperationResult>();
                foreach (var operation in request.Operations) results.Add(Apply(operation));
                int from = string.IsNullOrEmpty(request.PullCheckpoint) ? 0 : int.Parse(request.PullCheckpoint);
                var page = _changes.Skip(from).Take(request.MaximumRemoteChanges).ToList();
                return new SyncExchangeResponse
                {
                    OperationResults = results,
                    RemoteChanges = page,
                    NextPullCheckpoint = (from + page.Count).ToString(),
                    HasMoreRemoteChanges = from + page.Count < _changes.Count
                };
            }
        }

        private SyncOperationResult Apply(SyncOperation operation)
        {
            if (_results.TryGetValue(operation.OperationId, out var recorded))
                return new SyncOperationResult
                {
                    OperationId = operation.OperationId,
                    Disposition = recorded.Disposition == SyncOperationDisposition.Accepted
                        ? SyncOperationDisposition.AlreadyApplied : recorded.Disposition,
                    ResultVersionId = recorded.ResultVersionId, Code = recorded.Code, Message = recorded.Message
                };

            _versions.TryGetValue(operation.EntityId, out var current);
            var result = new SyncOperationResult { OperationId = operation.OperationId };
            if (operation.BaseVersionId != current)
            {
                result.Disposition = SyncOperationDisposition.Conflict;
                result.ResultVersionId = current;
                result.Code = "BASE_VERSION_CONFLICT";
                result.Message = "The entity changed on the server.";
            }
            else
            {
                result.Disposition = SyncOperationDisposition.Accepted;
                result.ResultVersionId = operation.VersionId;
                _versions[operation.EntityId] = operation.VersionId;
                _changes.Add(new SyncRemoteChange
                {
                    ChangeId = (_changes.Count + 1).ToString(), EntityId = operation.EntityId,
                    EntityType = operation.EntityType, Kind = operation.Kind, VersionId = operation.VersionId,
                    PreviousVersionId = current, PayloadJson = operation.PayloadJson, ChangedUtc = DateTime.UtcNow
                });
            }
            _results[operation.OperationId] = result;
            return result;
        }
    }
}
