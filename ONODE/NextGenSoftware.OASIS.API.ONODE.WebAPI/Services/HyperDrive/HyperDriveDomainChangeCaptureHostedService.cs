using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive
{
    /// <summary>
    /// Projects authoritative mutations made through ordinary OASIS APIs into the durable Edge change feed.
    /// The provider owns the change-stream checkpoint and projection transaction; this host only schedules it.
    /// </summary>
    public sealed class HyperDriveDomainChangeCaptureHostedService : BackgroundService
    {
        private readonly ILogger<HyperDriveDomainChangeCaptureHostedService> _logger;
        private readonly HyperDriveHostedProviderAccessor _providerAccessor;

        public HyperDriveDomainChangeCaptureHostedService(
            ILogger<HyperDriveDomainChangeCaptureHostedService> logger,
            HyperDriveHostedProviderAccessor providerAccessor)
        {
            _logger = logger;
            _providerAccessor = providerAccessor;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.OASISHyperDriveConfig?.EnableHostedSync != true)
            {
                _logger.LogInformation("Hosted HyperDrive domain change capture is disabled in OASIS DNA.");
                return;
            }

            var providerResult = await _providerAccessor.GetAsync().ConfigureAwait(false);
            if (providerResult == null || providerResult.IsError || providerResult.Result == null)
            {
                _logger.LogError("HyperDrive domain change capture is unavailable: {Message}",
                    providerResult?.Message ?? "The default domain change-capture provider could not be activated.");
                return;
            }
            if (!(providerResult.Result is IHostedHyperDriveProvider hostedProvider))
            {
                _logger.LogWarning(
                    "HyperDrive domain change capture is disabled because active failover provider {ProviderName} does not implement the hosted HyperDrive provider contract.",
                    providerResult.Result.ProviderName);
                return;
            }

            await EnsureDomainCaptureInitializedAsync(hostedProvider, stoppingToken).ConfigureAwait(false);

            var backoff = new HyperDriveWorkerBackoff();
            while (!stoppingToken.IsCancellationRequested)
            {
                await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                var captured = await hostedProvider.CaptureNextDomainChangesAsync(100, TimeSpan.FromSeconds(2),
                    stoppingToken).ConfigureAwait(false);
                if (captured.IsError)
                {
                    if (captured.ErrorCode == "MONGO_DOMAIN_CAPTURE_HISTORY_LOST")
                    {
                        _logger.LogCritical(captured.Exception,
                            "HyperDrive capture stopped ({Code}): {Message} Reconcile missed state before replacing its checkpoint and restarting capture.",
                            captured.ErrorCode, captured.Message);
                        return;
                    }
                    _logger.LogError(captured.Exception, "HyperDrive domain capture failed ({Code}): {Message}",
                        captured.ErrorCode, captured.Message);
                    await Task.Delay(backoff.NextDelay(false), stoppingToken).ConfigureAwait(false);
                    continue;
                }
                if (captured.Result?.RejectedCount > 0)
                    _logger.LogError(
                        "HyperDrive domain capture quarantined {RejectedCount} mutations. Inspect HyperDriveDomainCaptureDeadLetters before release.",
                        captured.Result.RejectedCount);
                // A lease contender returns immediately, so a successful empty result must also wait.
                var delay = backoff.NextDelay(captured.Result?.CapturedCount > 0 || captured.Result?.RejectedCount > 0);
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
            }
        }

        private async Task EnsureDomainCaptureInitializedAsync(IHostedHyperDriveDomainBackfillStore store,
            CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var backfill = await store.BackfillDomainStateAsync(250, stoppingToken).ConfigureAwait(false);
                if (backfill != null && !backfill.IsError && backfill.Result?.CaptureInitialized == true)
                {
                    _logger.LogInformation(
                        "HyperDrive domain capture initialized; {ProjectedCount} existing records were projected.",
                        backfill.Result.ProjectedCount);
                    return;
                }

                if (backfill?.ErrorCode == "MONGO_DOMAIN_BACKFILL_LEASE_UNAVAILABLE")
                {
                    _logger.LogInformation(
                        "Another ONODE replica is initializing HyperDrive domain capture; waiting for its migration lease.");
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken).ConfigureAwait(false);
                    continue;
                }

                throw new InvalidOperationException(
                    $"HyperDrive domain capture initialization failed ({backfill?.ErrorCode ?? "DOMAIN_BACKFILL_NO_RESULT"}): " +
                    (backfill?.Message ?? "The provider returned no initialized backfill result."), backfill?.Exception);
            }
        }
    }
}
