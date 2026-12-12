using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NativeRepository = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories.HolonRepository;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS
{
    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyConcreteReplicaAsync(
        CommittedHolonReplicaRequest request, bool initialize, CosmicStorageIdentity expectedStorage, CancellationToken token)
    {
        var result = new OASISResult<IEnumerable<IHolon>>();
        IClientSessionHandle session = null;
        var replay = false;
        var durable = false;
        var commitAttempted = false;
        string sessionId = null;
        long transactionNumber = 0;
        var duration = TimeSpan.FromSeconds(30);
        var elapsed = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(duration);
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();
            var remaining = duration - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
                throw new OperationCanceledException("MongoDB replica admission exceeded its deadline.", deadline.Token);
            return new AggregateOptions { Collation = Collation.Simple, MaxTime = remaining, BatchSize = 16, AllowDiskUse = false };
        }

        try
        {
            if (!IsProviderActivated || _holonRepository is not NativeRepository repository)
                throw new InvalidOperationException("Activate the native MongoDB receiver before applying a concrete replica.");
            if (expectedStorage == null)
                throw new ArgumentNullException(nameof(expectedStorage));
            var frozen = CommittedHolonReplicaPayload.Read(CommittedHolonReplicaPayload.Capture(request));
            session = await repository.OpenHeldTransactionAsync(deadline.Token).ConfigureAwait(false);
            var prepared = await repository.PrepareHeldConcreteReplicaAsync(session, frozen, initialize, expectedStorage,
                Options, deadline.Token).ConfigureAwait(false);
            result = await SaveGraphsAtomicAsync(frozen.Roots, frozen.SaveChildren, frozen.Recursive, frozen.MaxChildDepth, 0,
                prepared.Plan, frozen.ActorId, deadline.Token, expectedStorage: expectedStorage, ambient: session,
                replicaConcreteOwner: prepared.Owner, replicaConcreteCapture: prepared.Capture,
                markReplicaReceiptReplay: () => replay = true).ConfigureAwait(false);
            durable = !result.IsError && replay;
            if (!result.IsError && !replay)
            {
                sessionId = session.ServerSession.Id.ToJson();
                transactionNumber = session.WrappedCoreSession.CurrentTransaction.TransactionNumber;
                commitAttempted = true;
                await session.CommitTransactionAsync(deadline.Token).ConfigureAwait(false);
                durable = true;
            }
        }
        catch (Exception cause)
        {
            result = new() { IsError = true, ErrorCount = 1,
                ErrorCode = commitAttempted ? "COSMIC_WRITE_RECONCILIATION_REQUIRED"
                    : cause is OperationCanceledException ? "COSMIC_REPLICA_WRITE_CANCELLED" : "COSMIC_REPLICA_WRITE_INVALID",
                Message = commitAttempted ? "MongoDB replica commit requires reconciliation." : "MongoDB concrete replica admission failed.",
                Exception = commitAttempted ? new MongoTransactionReconciliationException(sessionId, transactionNumber, cause) : cause };
        }
        finally
        {
            if (session != null)
            {
                if (!commitAttempted)
                    try { if (session.IsInTransaction) await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception failure) { RecordCleanup(failure); }
                try { session.Dispose(); }
                catch (Exception failure) { RecordCleanup(failure); }
            }
        }
        return result;

        void RecordCleanup(Exception failure)
        {
            result.Exception = result.Exception == null ? failure : new AggregateException(result.Exception, failure);
            if (durable) { result.IsWarning = true; result.WarningCount++; }
            else
            {
                result.IsError = true;
                result.ErrorCount = Math.Max(1, result.ErrorCount);
                result.ErrorCode = "COSMIC_WRITE_RECONCILIATION_REQUIRED";
            }
        }
    }
}
