using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>Says once at start-up when late charges are the platform's cost because no switch-on date is set.</summary>
public sealed class SettlementChargeDateWarning(ILogger<SettlementChargeDateWarning> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (PlatformExposureRules.Current().SettlementChargesFromUtc == null)
            logger.LogWarning("USAGE_SETTLEMENT_DATE_NOT_SET: SubscriptionConfig.PlatformExposure.SettlementChargesFromUtc is empty, "
                + "so a charge arriving after its request's lease ended is the platform's cost, not the user's.");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
