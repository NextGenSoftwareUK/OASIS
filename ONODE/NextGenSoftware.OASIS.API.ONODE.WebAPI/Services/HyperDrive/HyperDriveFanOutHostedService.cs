using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive
{
    /// <summary>Runs ordered, durable provider fan-out for hosted HyperDrive synchronization.</summary>
    public sealed class HyperDriveFanOutHostedService : BackgroundService
    {
        private readonly ILogger<HyperDriveFanOutHostedService> _logger;
        private readonly HyperDriveHostedProviderAccessor _providerAccessor;
        private readonly string _workerId = $"{Environment.MachineName}:{Guid.NewGuid():N}";

        public HyperDriveFanOutHostedService(ILogger<HyperDriveFanOutHostedService> logger,
            HyperDriveHostedProviderAccessor providerAccessor)
        {
            _logger = logger;
            _providerAccessor = providerAccessor;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var config = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.OASISHyperDriveConfig;
            if (config?.EnableHostedSync != true)
            {
                _logger.LogInformation("Durable hosted HyperDrive synchronization is disabled in OASIS DNA.");
                return;
            }
            if (!config.AutoReplicationEnabled)
            {
                _logger.LogInformation("HyperDrive provider fan-out is disabled in OASIS DNA.");
                return;
            }

            var providerResult = await _providerAccessor.GetAsync().ConfigureAwait(false);
            if (providerResult == null || providerResult.IsError || providerResult.Result == null)
            {
                _logger.LogError("HyperDrive fan-out is unavailable: {Message}",
                    providerResult?.Message ?? "The default hosted sync provider could not be activated.");
                return;
            }
            if (!(providerResult.Result is IHostedHyperDriveSyncStore))
            {
                _logger.LogWarning(
                    "HyperDrive fan-out is disabled because active failover provider {ProviderName} does not expose the authoritative sync store contract.",
                    providerResult.Result.ProviderName);
                return;
            }
            if (!(providerResult.Result is IHostedHyperDriveFanOutStore fanOutStore))
            {
                _logger.LogWarning(
                    "HyperDrive fan-out is disabled because active failover provider {ProviderName} does not expose a durable fan-out outbox.",
                    providerResult.Result.ProviderName);
                return;
            }

            var targets = ResolveTargets(providerResult.Result);
            var dispatcher = new HostedHyperDriveFanOutDispatcher(fanOutStore,
                new OASISProviderFanOutHandler(targets), _workerId);
            _logger.LogInformation("HyperDrive fan-out worker {WorkerId} started with {TargetCount} explicit targets.",
                _workerId, targets.Count);

            var backoff = new HyperDriveWorkerBackoff();
            while (!stoppingToken.IsCancellationRequested)
            {
                await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                var dispatched = await dispatcher.DispatchOnceAsync(25, TimeSpan.FromMinutes(2), stoppingToken)
                    .ConfigureAwait(false);
                if (dispatched.IsError)
                    _logger.LogError("HyperDrive fan-out failed ({Code}): {Message}", dispatched.ErrorCode, dispatched.Message);
                var delay = backoff.NextDelay(!dispatched.IsError && dispatched.Result?.ClaimedCount > 0);
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
            }
        }

        private IReadOnlyList<IHyperDriveIdempotentReplicationTarget> ResolveTargets(
            IOASISStorageProvider sourceProvider)
        {
            var targets = new List<IHyperDriveIdempotentReplicationTarget>();
            foreach (var providerType in ProviderManager.Instance.GetProvidersThatAreAutoReplicating())
            {
                var provider = ProviderManager.Instance.GetStorageProvider(providerType.Value);
                if (provider == null)
                    throw new InvalidOperationException($"Configured replication provider '{providerType.Name}' is not registered.");
                if (ReferenceEquals(provider, sourceProvider)) continue;
                if (!(provider is IHyperDriveIdempotentReplicationTarget target))
                {
                    _logger.LogWarning(
                        "Replication provider {ProviderName} does not advertise the hosted idempotent fan-out capability and will remain on the legacy replication path.",
                        provider.ProviderName);
                    continue;
                }
                targets.Add(target);
            }
            return targets;
        }
    }
}
