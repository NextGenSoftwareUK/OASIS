using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>The subscription store cannot be reached or prepared just now.</summary>
    public sealed class SubscriptionStoreUnavailableException : Exception
    {
        public SubscriptionStoreUnavailableException(Exception inner)
            : base("The subscription store cannot be reached. Please try again shortly.", inner) { }
    }

    /// <summary>Prepares the subscription store after start-up, without holding the start-up up: a bounded number of tries.</summary>
    public sealed class SubscriptionStoreInitializer : BackgroundService
    {
        private const int Attempts = 10;
        private readonly IServiceProvider _services;
        private readonly ILogger<SubscriptionStoreInitializer> _logger;

        public SubscriptionStoreInitializer(IServiceProvider services, ILogger<SubscriptionStoreInitializer> logger)
        {
            _services = services;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();
            for (int attempt = 1; attempt <= Attempts && !stoppingToken.IsCancellationRequested; attempt++)
            {
                try
                {
                    // Resolved here, so a host with no store configured still starts and says why.
                    var store = _services.GetRequiredService<MongoSubscriptionUsageRepository>();
                    await Task.Run(store.EnsureStoreReady, stoppingToken);
                    _logger.LogInformation("SUBSCRIPTION_STORE_READY: indexes are in place.");
                    return;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogError(exception, "SUBSCRIPTION_STORE_UNAVAILABLE: attempt {Attempt} of {Attempts}", attempt, Attempts);
                }
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, 5 * attempt)), stoppingToken); }
                catch (OperationCanceledException) { return; }
            }
            if (!stoppingToken.IsCancellationRequested)
                _logger.LogError("SUBSCRIPTION_STORE_UNAVAILABLE: no more background attempts; the next use of the store tries again.");
        }
    }
}
