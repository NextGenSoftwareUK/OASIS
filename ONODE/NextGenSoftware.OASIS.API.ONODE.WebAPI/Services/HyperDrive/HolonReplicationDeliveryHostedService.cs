using System;
using System.Linq;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive
{
    /// <summary>
    /// Delivers HyperDrive V2 replication obligations. Owned writes enrol their replicas in the authority's native outbox
    /// atomically with the write (<see cref="HolonReplicationRoutes"/>); this worker claims each pending obligation and
    /// applies it to the target provider through <see cref="HolonOutboxDispatcher"/>, with leases, retries and
    /// reconciliation handled by the outbox. It runs right after every enrolled commit and on a poll for retries.
    /// </summary>
    public sealed class HolonReplicationDeliveryHostedService : BackgroundService
    {
        private static readonly TimeSpan Poll = TimeSpan.FromSeconds(15);
        private const int MaximumRoundsPerTarget = 20;
        private readonly ILogger<HolonReplicationDeliveryHostedService> _logger;
        private readonly Func<ProviderManager> _providers;
        private readonly Func<bool> _isReady;
        private readonly Func<long> _perRecordFromSequence = () =>
            OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.OASISHyperDriveConfig?.PerRecordDeliveryFromSequence ?? 0;
        private readonly Func<int> _retireFileAfterSeconds = () =>
            OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.OASISHyperDriveConfig?.ReplicaFileRetireAfterSeconds
                ?? new OASISHyperDriveConfig().ReplicaFileRetireAfterSeconds;
        // The declared id only: the RAILWAY_SERVICE_ID fallback is shared by every replica of a service, so it cannot show
        // that one replica's file replaced another's.
        internal Func<string> HostInstanceId { get; set; } = () => OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.ONET?.InstanceId;
        // An id alone does not prove replacement: two replicas may share it, and one of them being off then looks replaced.
        // Off until the operator can declare the service single-instance.
        internal Func<bool> SingleInstanceHost { get; set; } = () => false;
        internal IHyperDriveClock Clock { get; set; } = new SystemHyperDriveClock();
        private Task<OASISResult<HolonReplicaFileState>> RenewAsync(IHolonReplicationDestinationLifecycle files,
            CosmicStorageIdentity mine, CancellationToken cancellationToken)
        {
            var retireAfter = TimeSpan.FromSeconds(_retireFileAfterSeconds());
            return files is IHolonReplicaHostLifecycle hosted
                ? hosted.RenewDestinationAsync(mine, retireAfter, SingleInstanceHost() ? HostInstanceId() : null, Clock.UtcNow, cancellationToken)
                : files.RenewDestinationAsync(mine, retireAfter, cancellationToken);
        }
        internal Func<OASISHyperDriveConfig> RefillSettings { get; set; } = () =>
            OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.OASISHyperDriveConfig ?? new OASISHyperDriveConfig();
        // How many deliveries, and for how long, may wait for a file that is being filled before they resume.
        internal int MaximumWaitingDeliveries { get; set; } = 10000;
        internal TimeSpan MaximumDeliveryWait { get; set; } = TimeSpan.FromHours(24);
        // One refill batch per file at a time, apart from the delivery pass so other stores are not kept waiting.
        private readonly Dictionary<(ProviderType Source, ProviderType Target), Task> _refills = new();
        internal Task RefillIdleAsync() => Task.WhenAll(_refills.Values);
        private readonly IHolonReplicationAuthorizationPolicy _authorization;
        // Authorization context schema, not a claim of persisted endpoint binding.
        private static readonly Guid AuthorizationContextVersion = new Guid("e1d13ed7-2146-4f40-a799-c2bbbfd9113f");
        private readonly Dictionary<ProviderType,string> _routeContinuations=new Dictionary<ProviderType,string>();
        private readonly HashSet<(ProviderType Source, ProviderType Target)> _approvedDestinations = new();
        private readonly string _workerId = $"replication:{Environment.MachineName}:{Guid.NewGuid():N}";
        private readonly SemaphoreSlim _committed = new SemaphoreSlim(0, 1);

        public HolonReplicationDeliveryHostedService(ILogger<HolonReplicationDeliveryHostedService> logger)
            : this(logger, new CommittedOwnerReplicationPolicy()) { }

        public HolonReplicationDeliveryHostedService(ILogger<HolonReplicationDeliveryHostedService> logger,
            IHolonReplicationAuthorizationPolicy authorization)
            : this(logger, () => ProviderManager.Instance,
                () => OASISBootLoader.OASISBootLoader.IsOASISBooted &&
                    OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.HyperDriveMode == HyperDriveModes.V2, authorization) { }

        /// <summary>Host-owned registry and readiness dependencies. Both construction
        /// paths use the same delivery loop and native outbox transaction owners.</summary>
        public HolonReplicationDeliveryHostedService(ILogger<HolonReplicationDeliveryHostedService> logger,
            Func<ProviderManager> providers, Func<bool> isReady)
            : this(logger, providers, isReady, new CommittedOwnerReplicationPolicy()) { }

        public HolonReplicationDeliveryHostedService(ILogger<HolonReplicationDeliveryHostedService> logger,
            Func<ProviderManager> providers, Func<bool> isReady, IHolonReplicationAuthorizationPolicy authorization)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _providers = providers ?? throw new ArgumentNullException(nameof(providers));
            _isReady = isReady ?? throw new ArgumentNullException(nameof(isReady));
            _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        }

        internal HolonReplicationDeliveryHostedService(ILogger<HolonReplicationDeliveryHostedService> logger,
            Func<ProviderManager> providers, Func<bool> isReady, Func<long> perRecordFromSequence)
            : this(logger, providers, isReady) => _perRecordFromSequence = perRecordFromSequence;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            void OnCommitted(NextGenSoftware.OASIS.API.Core.Enums.ProviderType _)
            {
                if (_committed.CurrentCount == 0)
                    try { _committed.Release(); } catch (SemaphoreFullException) { }
            }

            HolonReplicationRoutes.EnrolledWriteCommitted += OnCommitted;
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                    if (_isReady())
                    {
                        try
                        {
                            await DeliverAsync(stoppingToken);
                            _logger.LogDebug("HyperDrive replication delivery pass completed.");
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                        catch (Exception exception) { _logger.LogError(exception, "HyperDrive replication delivery pass failed."); }
                    }
                    try { await _committed.WaitAsync(Poll, stoppingToken); }
                    catch (OperationCanceledException) { break; }
                }
            }
            finally
            {
                HolonReplicationRoutes.EnrolledWriteCommitted -= OnCommitted;
                try { await RefillIdleAsync(); }
                catch (OperationCanceledException) { }
            }
        }

        private sealed class ReconciliationTarget(string target,string code) : IHyperDriveIdempotentReplicationTarget
        {
            public string ReplicationTargetId=>target;
            public Task<OASISResult<bool>> ApplyReplicatedMutationAsync(HostedSyncFanOutItem item,CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return Task.FromResult(new OASISResult<bool>{IsError=true,ErrorCount=1,ErrorCode=code,
                    Message="The persisted automatic route does not match the native source,target or current policy. Explicit reconciliation is required; no replica was applied."});
            }
        }

        private readonly HashSet<NextGenSoftware.OASIS.API.Core.Enums.ProviderType> _unavailableSources = new();

        /// <summary>
        /// Background polling must not be what starts a store: an on-demand sidecar starts only for a real query, and a
        /// store that failed to activate is tried again only once something else has activated it.
        /// </summary>
        private bool ShouldPoll(IOASISStorageProvider provider)
        {
            if (IsAsleep(provider.ProviderType.Value)) return false;
            if (provider.IsProviderActivated) return true;
            var type = provider.ProviderType.Value;
            return !_unavailableSources.Contains(type) && !Cql.CqlSandboxSidecar.IsDeferred(type);
        }

        // The on-demand HoloOASIS conductor is used only if it was already running when the pass began, and then it cannot stop until the pass ends.
        private bool _holoIsHeld;
        private bool IsAsleep(NextGenSoftware.OASIS.API.Core.Enums.ProviderType type)
            => type == NextGenSoftware.OASIS.API.Core.Enums.ProviderType.HoloOASIS && Cql.HoloOasisOnDemand.Current != null && !_holoIsHeld;

        private const int MaximumListedObligations = 1000;

        /// <summary>This host's identity for each replica store it may poll whose completeness is tracked: its own per-host
        /// files, and tracked server stores.</summary>
        private async Task<Dictionary<ProviderType, CosmicStorageIdentity>> ReadOwnPerHostStoresAsync(ProviderManager manager,
            CancellationToken cancellationToken)
        {
            var own = new Dictionary<ProviderType, CosmicStorageIdentity>();
            foreach (var member in manager.GetAllRegisteredProviders().OfType<IOASISStorageProvider>().ToList())
            {
                var type = member.ProviderType.Value;
                if (!HolonReplicaRefill.IsTracked(type) || member is not IBoundCommittedHolonReplicaStorageProvider
                    || !ShouldPoll(member)) continue;
                try
                {
                    own[type] = await HolonReplicationRouteBinding.CapturePinnedAsync(
                        HolonReplicationRoutes.ResolveBindingProvider(manager, type), cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception cause) { _logger.LogWarning(cause, "Replication store {Store} on this host is unavailable.", type); }
            }
            return own;
        }

        /// <summary>Starts the next batch for each replica file of this host that is not complete, when refill is switched
        /// on, and returns the files that must receive no deliveries until they are complete: delivering to a partly filled
        /// file would hold every change to a record not copied yet. Past the limit on waiting, deliveries resume and the
        /// file stays incomplete.</summary>
        private async Task<HashSet<string>> RefillAsync(ProviderManager manager, ProviderType sourceType,
            IOASISStorageProvider source, CosmicStorageIdentity sourceStorage, IHolonReplicationRouteInventoryOutbox inventory,
            IReadOnlyDictionary<ProviderType, CosmicStorageIdentity> own, CancellationToken cancellationToken)
        {
            var filling = new HashSet<string>(StringComparer.Ordinal);
            var settings = RefillSettings();
            if (!settings.ReplicaRefillEnabled || source is not IHolonReplicaRefillSource refill
                || inventory is not IHolonReplicationDestinationLifecycle files) return filling;
            foreach (var target in manager.GetQueuedReplicationProviders())
            {
                if (target == sourceType || !own.TryGetValue(target, out var mine)) continue;
                var state = await RenewAsync(files, mine, cancellationToken);
                if (state.IsError || state.Result != HolonReplicaFileState.Unfilled) continue;
                var route = new HolonReplicationRouteBinding(sourceStorage, mine, _authorization.BindingIdentity);
                var wait = await refill.ReadRefillWaitAsync(sourceStorage, mine, route.TargetId, MaximumWaitingDeliveries + 1,
                    cancellationToken);
                var overdue = wait.Waiting > MaximumWaitingDeliveries
                    || wait.SinceUtc is { } since && DateTime.UtcNow - since > MaximumDeliveryWait;
                if (!overdue) filling.Add(mine.BindingFingerprint);
                else _logger.LogWarning("Refill {Source} -> {Target}: deliveries have waited too long or are too many; "
                    + "they resume and the copy stays incomplete.", sourceType, target);

                if (_refills.TryGetValue((sourceType, target), out var running) && !running.IsCompleted)
                {
                    if (!overdue) continue;
                    await running;
                }
                var replica = manager.ResolveStorageProvider(target);
                if (replica.IsError || replica.Result == null)
                {
                    _logger.LogWarning("Refill {Source} -> {Target} waiting: {Message}", sourceType, target, replica.Message);
                    continue;
                }
                async Task RunBatch()
                {
                    try
                    {
                        await HolonReplicaRefill.RunBatchAsync(refill, source, replica.Result, route,
                            settings.ReplicaRefillRecordsPerSecond, TimeSpan.FromSeconds(settings.ReplicaRefillRetrySeconds),
                            message => _logger.LogWarning("Refill {Source} -> {Target}: {Message}", sourceType, target, message),
                            cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                    catch (Exception cause)
                    {
                        _logger.LogWarning(cause, "Refill {Source} -> {Target} failed; the copy stays incomplete.", sourceType, target);
                    }
                }
                // With deliveries resumed to this file, the batch and they take turns.
                if (overdue) await RunBatch();
                else _refills[(sourceType, target)] = Task.Run(RunBatch, cancellationToken);
            }
            return filling;
        }

        /// <summary>Writes into each replica this host delivers to the time the source queue was read, with the records
        /// still waiting or held for it.</summary>
        private async Task ConfirmCaughtUpAsync(ProviderManager manager, ProviderType sourceType, CosmicStorageIdentity sourceStorage,
            IHolonReplicationRouteInventoryOutbox inventory, IReadOnlyDictionary<ProviderType, CosmicStorageIdentity> own,
            IHolonReplicaRefillSource refill, CancellationToken cancellationToken)
        {
            // With replication off, writes are not queued, so an empty queue says nothing about a replica.
            var replicating = manager.GetQueuedReplicationProviders();
            if (replicating.Count == 0 || inventory is not IHolonReplicationDestinationCatalogue catalogue
                || inventory is not IHolonReplicationUnfinishedRecords queue) return;

            foreach (var target in replicating)
            {
                if (target == sourceType || manager.GetStorageProvider(target) is not { } member || !ShouldPoll(member)) continue;
                HolonReplicationRouteBinding route;
                // A replica file or tracked store that was never filled, or was retired, is marked incomplete. So is any
                // other server store: nothing proves that one was ever filled.
                var filled = false;
                if (HolonReplicationRoutes.IsPerHostStore(target)
                    || HolonReplicaRefill.IsTracked(target) && catalogue is IHolonReplicationDestinationLifecycle)
                {
                    if (catalogue is not IHolonReplicationDestinationLifecycle files || !own.TryGetValue(target, out var mine))
                        continue;
                    var state = await RenewAsync(files, mine, cancellationToken);
                    if (state.IsError)
                    {
                        _logger.LogWarning("Replica file {Source} -> {Target} not renewed: {Message}", sourceType, target, state.Message);
                        continue;
                    }
                    filled = state.Result == HolonReplicaFileState.Filled;
                    route = new HolonReplicationRouteBinding(sourceStorage, mine, _authorization.BindingIdentity);
                }
                else
                {
                    var approval = await catalogue.ReadDestinationBindingAsync(target, cancellationToken);
                    route = approval.IsError ? null : approval.Result?.Route;
                }
                if (route == null) continue;
                var resolved = manager.ResolveStorageProvider(target);
                if (resolved.IsError || resolved.Result is not IHolonReplicaCaughtUpStore replica) continue;
                // Taken before the queue is read: the age of the mark is the age of what was read.
                var asOf = DateTime.UtcNow;
                var unfinished = filled
                    ? await queue.ReadUnfinishedRecordsAsync(route.TargetStorage, MaximumListedObligations, cancellationToken)
                    : new OASISResult<HolonReplicationUnfinished>(new HolonReplicationUnfinished(null, false));
                if (unfinished.IsError || unfinished.Result == null)
                {
                    _logger.LogWarning("Caught-up mark {Source} -> {Target} not confirmed: {Message}", sourceType, target, unfinished.Message);
                    continue;
                }
                var listed = unfinished.Result;
                // Records found only on the file, or not verified, when it was filled are not served from it.
                if (filled && refill != null)
                    listed = new HolonReplicationUnfinished(listed.Records.Concat(await refill.ReadUnservedRecordsAsync(
                        sourceStorage, route.TargetStorage, cancellationToken)), listed.IsComplete);
                var marked = await replica.ConfirmCaughtUpAsync(route, asOf, listed, cancellationToken);
                if (marked.IsError)
                    _logger.LogWarning("Caught-up mark {Source} -> {Target} not written: {Code} {Message}",
                        sourceType, target, marked.ErrorCode, marked.Message);
            }
        }

        internal async Task DeliverAsync(CancellationToken cancellationToken)
        {
            using var holo = Cql.HoloOasisOnDemand.Current?.TryHold();
            _holoIsHeld = holo != null;
            var manager=_providers();
            HolonReplicationRoutes.UseAuthorizationBinding(manager,()=>_authorization.BindingIdentity);
            var approvals = await HolonReplicationRoutes.ApproveDestinationsAsync(manager, _approvedDestinations,
                type => manager.GetStorageProvider(type) is { } member ? ShouldPoll(member) : !IsAsleep(type), cancellationToken);
            if (approvals.IsError) _logger.LogWarning("{Message}", approvals.Message);
            var ownStores = await ReadOwnPerHostStoresAsync(manager, cancellationToken);
            // Another host's file is that host's to deliver: claiming its obligation here would hold it.
            bool BelongsToAnotherHost(HolonReplicationRouteBinding route)
                => HolonReplicationRoutes.IsPerHostStore(route.TargetStorage.Authority)
                    && (!ownStores.TryGetValue(route.TargetStorage.Authority, out var mine)
                        || mine.BindingFingerprint != route.TargetStorage.BindingFingerprint);
            var storage=manager.GetAllRegisteredProviders().OfType<IOASISStorageProvider>().ToList();
            foreach(var source in storage.Where(provider=>provider is IHolonReplicationOutboxSource))
            {
                var sourceType=source.ProviderType.Value;
                if(!ShouldPoll(source)) continue;
                var activated=manager.ResolveStorageProvider(sourceType);
                if(activated.IsError || activated.Result is not IBoundHolonReplicationOutboxSource outboxSource)
                {
                    _unavailableSources.Add(sourceType);
                    _logger.LogWarning("{Source} is unavailable for replication ({Message}). It stays in the replication and failover lists; " +
                        "this background pass leaves it alone until something else activates it. Logged once per start.", sourceType, activated.Message);
                    continue;
                }
                _unavailableSources.Remove(sourceType);
                CosmicStorageIdentity sourceStorage;
                try { sourceStorage=await HolonReplicationRouteBinding.CapturePinnedAsync(activated.Result,cancellationToken); }
                catch(OperationCanceledException)when(cancellationToken.IsCancellationRequested){throw;}
                catch(Exception cause){_logger.LogWarning(cause,"Replication source binding {Source} unavailable.",sourceType);continue;}
                var outbox=outboxSource.GetBoundHolonReplicationOutbox(sourceStorage);
                if(outbox.IsError || outbox.Result is not IHolonReplicationRouteInventoryOutbox inventory)
                {_logger.LogWarning("Replication source {Source} has no verified route inventory: {Message}",sourceType,outbox.Message);continue;}
                var policy=_authorization.BindingIdentity;
                var olderRoutes=new Dictionary<string,HolonReplicationRouteBinding>(StringComparer.Ordinal);
                var olderDiscovered=false;
                var olderComplete=true;
                async Task ReadOlderBindings()
                {
                    if(olderDiscovered)return;
                    olderDiscovered=true;
                    // Format1 bound routes have hashes but no stored descriptors.
                    // Only that protocol version requires fresh destination proof.
                    foreach(var target in storage.Where(value=>value.ProviderType.Value!=sourceType && value is IBoundCommittedHolonReplicaStorageProvider))
                    {
                        // Unknown, not changed: a route to a store that is not being polled keeps waiting.
                        if(!ShouldPoll(target)){olderComplete=false;continue;}
                        try
                        {
                            var targetProvider=HolonReplicationRoutes.ResolveBindingProvider(manager,target.ProviderType.Value);
                            var targetStorage=await HolonReplicationRouteBinding.CapturePinnedAsync(targetProvider,cancellationToken);
                            var binding=new HolonReplicationRouteBinding(sourceStorage,targetStorage,policy);
                            olderRoutes.Add(binding.TargetId,binding);
                        }
                        catch(OperationCanceledException)when(cancellationToken.IsCancellationRequested){throw;}
                        catch(Exception cause){olderComplete=false;_logger.LogWarning(cause,"Replication target binding {Target} unavailable.",target.ProviderType.Value);}
                    }
                }
                var filling=await RefillAsync(manager,sourceType,activated.Result,sourceStorage,inventory,ownStores,cancellationToken);
                _routeContinuations.TryGetValue(sourceType,out var after);
                // Bounded work per pass; continue next pass rather than starving
                // later routes behind a large retained reconciliation backlog.
                for(var pageIndex=0;pageIndex<8;pageIndex++)
                {
                    var page=await inventory.ReadRouteHeadsAsync(64,after,cancellationToken);
                    if(page.IsError || page.Result==null){_logger.LogWarning("Replication route inventory {Source} failed: {Message}",sourceType,page.Message);break;}
                    foreach(var head in page.Result.Heads)
                    {
                        var legacy=head.TargetId.StartsWith("hyperdrive-target:",StringComparison.Ordinal);
                        if(!legacy && !head.TargetId.StartsWith("hyperdrive-target-v2:",StringComparison.Ordinal))continue;
                        if(head.NativeRoute != null && BelongsToAnotherHost(head.NativeRoute))continue;
                        var held = head.State == HolonDeliveryState.ReconciliationRequired;
                        if (held && (legacy || !HolonDeliveryOrdering.MayPassHeldHead(head.Sequence, _perRecordFromSequence())))
                        {
                            _logger.LogWarning("Replication {Source} -> {Target} blocked at sequence {Sequence}, operation {OperationId}: {Code}.",
                                sourceType, head.TargetId, head.Sequence, head.OperationId, head.ErrorCode);
                            continue;
                        }
                        IHyperDriveIdempotentReplicationTarget receiver=null;
                        HolonReplicationRouteBinding binding=null;
                        if(legacy)
                            receiver=new ReconciliationTarget(head.TargetId,"COSMIC_REPLICATION_ROUTE_UNBOUND");
                        else if(head.NativeRoute != null)
                        {
                            // Readiness validated descriptor,checksum and target
                            // membership in the native source snapshot. Never
                            // replace that meaning with a fresh target capture.
                            binding=head.NativeRoute;
                            if(binding.SourceStorage.BindingFingerprint != sourceStorage.BindingFingerprint || binding.PolicyBinding != policy)
                                receiver=new ReconciliationTarget(head.TargetId,"COSMIC_REPLICATION_ROUTE_CHANGED");
                        }
                        else
                        {
                            await ReadOlderBindings();
                            if(!olderRoutes.TryGetValue(head.TargetId,out binding))
                            {
                                // Without a stored descriptor, an unknown per-host target may be another host's file.
                                if(!olderComplete || ownStores.Keys.Where(HolonReplicationRoutes.IsPerHostStore).Any(type=>head.TargetId.StartsWith("hyperdrive-target-v2:"+type+":",StringComparison.Ordinal)))continue;
                                receiver=new ReconciliationTarget(head.TargetId,"COSMIC_REPLICATION_ROUTE_CHANGED");
                            }
                        }
                        // A retired or changed route with a held head is never touched: its receiver would hold more of it.
                        if(held && receiver != null) continue;
                        if(receiver == null)
                        {
                            if(IsAsleep(binding.TargetStorage.Authority))continue;      // the delivery stays queued until something else starts it
                            if(filling.Contains(binding.TargetStorage.BindingFingerprint))continue;      // queued until the file is filled
                            var resolved=manager.ResolveStorageProvider(binding.TargetStorage.Authority);
                            if(resolved.IsError || resolved.Result is not IBoundCommittedHolonReplicaStorageProvider native)
                            {_logger.LogWarning("Replication receiver {Target} unavailable: {Message}",head.TargetId,resolved.Message);continue;}
                            receiver=new CommittedHolonReplicaTarget(head.TargetId,native,binding.TargetStorage.Authority,
                                binding.SourceId,sourceType,_authorization,"hyperdrive-bound-routing-v2",AuthorizationContextVersion,
                                binding.PolicyBinding,binding.TargetStorage);
                        }
                        var dispatcher=new HolonOutboxDispatcher(outbox.Result,new[]{receiver},_workerId);
                        for(var round=0;round<MaximumRoundsPerTarget;round++)
                        {
                            var delivered=await dispatcher.DispatchOnceAsync(head.TargetId,cancellationToken:cancellationToken);
                            if(delivered.IsError){_logger.LogWarning("Replication delivery {Source} -> {Target} failed: {Message}",sourceType,head.TargetId,delivered.Message);break;}
                            var counts=delivered.Result;
                            if(counts.CompletedCount>0 || counts.DeferredCount>0 || counts.ReconciliationCount>0)
                                _logger.LogInformation("Replication {Source} -> {Target}: {Completed} delivered, {Deferred} deferred, {Reconcile} need reconciliation.",
                                    sourceType,head.TargetId,counts.CompletedCount,counts.DeferredCount,counts.ReconciliationCount);
                            if(counts.ClaimedCount==0 || counts.CompletedCount==0)break;
                        }
                    }
                    after=page.Result.NextAfterTargetId;
                    _routeContinuations[sourceType]=after;
                    if(after==null)break;
                }
                await ConfirmCaughtUpAsync(manager, sourceType, sourceStorage, inventory, ownStores,
                    activated.Result as IHolonReplicaRefillSource, cancellationToken);
            }
        }
    }
}
