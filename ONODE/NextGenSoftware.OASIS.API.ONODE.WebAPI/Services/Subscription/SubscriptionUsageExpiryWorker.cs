using System;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed class SubscriptionUsageExpiryWorker : BackgroundService
    {
        private readonly ISubscriptionUsageRepository _repository;
        private readonly IPlatformExposureStore _exposure;
        private readonly ILogger<SubscriptionUsageExpiryWorker> _logger;
        private static readonly Meter Meter = new("OASIS.WEB4.SubscriptionLedger", "1.0.0");
        private static readonly Counter<long> Expired = Meter.CreateCounter<long>("subscription.reservations.expired");
        private static readonly Counter<long> Failures = Meter.CreateCounter<long>("subscription.expiry.failures");
        public SubscriptionUsageExpiryWorker(ISubscriptionUsageRepository repository, IPlatformExposureStore exposure, ILogger<SubscriptionUsageExpiryWorker> logger)
            { _repository = repository; _exposure = exposure; _logger = logger; }
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield(); // Host start-up never waits for the store.
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            do
            {
                try
                {
                    await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                    int count = await _repository.ExpireAsync(DateTime.UtcNow, 500, stoppingToken);
                    if (count > 0)
                    {
                        Expired.Add(count);
                        _logger.LogWarning("{Count} subscription execution leases expired; reserved exposure requires provider reconciliation", count);
                    }
                    var scan = await _exposure.MoveUnknownOutcomeHoldsAsync(PlatformExposureRules.Current(), DateTime.UtcNow, 200, stoppingToken);
                    if (scan.Moved > 0 || scan.Flagged > 0)
                        _logger.LogWarning("Unknown-outcome holds: {Moved} (USD {MovedUsd}) moved to platform exposure, {Flagged} above the user cap flagged for an administrator", scan.Moved, scan.MovedUsd, scan.Flagged);
                    foreach (var month in scan.MonthsOverThreshold)
                        _logger.LogWarning("Platform exposure for {Month} is USD {ExposureUsd}, above the alert threshold", month.Key, month.Value);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    Failures.Add(1);
                    _logger.LogError(ex, "Subscription reservation expiry scan failed; retry at the next scheduled scan, reservations remain held");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
    }
}
