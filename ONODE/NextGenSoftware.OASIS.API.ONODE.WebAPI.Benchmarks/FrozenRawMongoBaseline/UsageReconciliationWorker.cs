// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/SubscriptionReconciliation/UsageReconciliationWorker.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline;

/// <summary>Scans distinct account-month keys from audit, projections and external evidence. Never changes accounting totals.</summary>
public sealed class UsageReconciliationWorker : BackgroundService
{
    private readonly FrozenRawMongoUsageReconciler _reconciler;
    private readonly StripeUsageEvidenceReader _stripe;
    private readonly ISubscriptionService _subscriptions;
    private readonly ILogger<UsageReconciliationWorker> _logger;
    private readonly System.Collections.Generic.HashSet<string> _unsubscribedLogged = new();
    public UsageReconciliationWorker(FrozenRawMongoUsageReconciler reconciler, StripeUsageEvidenceReader stripe,
        ISubscriptionService subscriptions, ILogger<UsageReconciliationWorker> logger)
    { _reconciler = reconciler; _stripe = stripe; _subscriptions = subscriptions; _logger = logger; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        string cursor = "";
        bool initialized = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                if (!initialized)
                {
                    await _reconciler.InitializeAsync(stoppingToken);
                    initialized = true;
                }

                var work = await _reconciler.GetWorkAsync(cursor, 25, stoppingToken);
                foreach (var account in work)
                {
                    try
                    {
                        var subscription = await _subscriptions.GetSubscriptionAsync(account.UserId);
                        if (subscription == null)
                        {
                            // A ledger account without a subscription has nothing to reconcile against Stripe. This is a known,
                            // handled state, not a failed check: no critical log and no failure write every scan.
                            if (_unsubscribedLogged.Add(account.Id))
                                _logger.LogWarning("USAGE_ACCOUNT_RECONCILIATION_SKIPPED account={Account}; the ledger account has no subscription", account.Id);
                            cursor = account.Id;
                            continue;
                        }
                        await _stripe.CollectAsync(subscription.StripeCustomerId, account.UserId, account.Month, stoppingToken);
                        var report = await _reconciler.ReconcileAsync(account.UserId, account.Month, stoppingToken);
                        if (report.ActionRequired)
                            _logger.LogError("USAGE_RECONCILIATION_ACTION_REQUIRED report={ReportId} findings={Findings} unsettled={Unsettled}",
                                report.Id, report.Findings.Count, report.UnsettledOperations);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                    catch (Exception ex)
                    {
                        // Persist failure before advancing; one invalid account must not starve later accounts.
                        await _reconciler.RecordFailedCheckAsync(account.UserId, account.Month, ex.GetType().Name, stoppingToken);
                        _logger.LogCritical(ex, "USAGE_ACCOUNT_RECONCILIATION_FAILED account={Account}; recheck on the next complete scan", account.Id);
                    }
                    cursor = account.Id;
                }
                if (work.Count < 25) cursor = "";
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // A failed cycle is visible and not represented as a balanced report. Retry the same cursor next cycle.
                _logger.LogCritical(ex, "USAGE_RECONCILIATION_FAILED cursor={Cursor}; retrying after 60 seconds", cursor);
            }
            await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
        }
    }
}

public static class UsageReconciliationRegistration
{
    public static IServiceCollection AddUsageReconciliation(this IServiceCollection services, bool startWorker = true)
    {
        services.AddSingleton<FrozenRawMongoUsageReconciler>();
        services.AddHttpClient<StripeUsageEvidenceReader>(client => client.Timeout = TimeSpan.FromSeconds(30));
        if (startWorker)
            services.AddHostedService<UsageReconciliationWorker>();
        return services;
    }
}
