using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases
{
    /// <summary>Returns recalled and expiring blocks while running, and settles every block when the host stops (deploy,
    /// restart or Railway sleep).</summary>
    public sealed class BlockLeaseHostedService : BackgroundService
    {
        private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan ShutdownLimit = TimeSpan.FromSeconds(10);
        private readonly BlockLeaseNode _node;
        private readonly ILogger<BlockLeaseHostedService> _logger;

        public BlockLeaseHostedService(BlockLeaseNode node, ILogger<BlockLeaseHostedService> logger)
        {
            _node = node;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(SweepInterval);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try { await _node.SweepAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception error) { _logger.LogError(error, "Billing block leases could not be swept; they are retried."); }
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            await base.StopAsync(cancellationToken);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(ShutdownLimit);
            var (unsettled, failure) = await _node.SettleAllAsync(limit.Token);
            if (failure != null)
                _logger.LogError(failure, "{Count} counted requests were not settled before shutdown and are free to their customers.", unsettled);
        }
    }
}
