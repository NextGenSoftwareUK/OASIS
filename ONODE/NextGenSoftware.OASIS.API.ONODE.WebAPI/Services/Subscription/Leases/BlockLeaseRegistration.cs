using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases
{
    public static class BlockLeaseRegistration
    {
        /// <summary>Puts block leases in front of the per-operation ledger. Called only when the DNA switch is on.</summary>
        public static void AddBlockLeases(IServiceCollection services)
        {
            services.AddSingleton(provider => new BlockLeaseNode(
                new BlockLeaseLedger(provider.GetRequiredService<LedgerStore>(), new StoreClock(provider.GetRequiredService<OurWorldHolonStore>())),
                provider.GetService<ISubscriptionUsagePolicyProvider>() ?? new SubscriptionUsagePolicyProvider(), TimeProvider.System));
            // Registered after the per-operation repository, so this is the one resolved.
            services.AddSingleton<ISubscriptionUsageRepository>(provider => new BlockLeaseUsageRepository(
                provider.GetRequiredService<MongoSubscriptionUsageRepository>(), provider.GetRequiredService<BlockLeaseNode>(), TimeProvider.System));
            services.AddHostedService<BlockLeaseHostedService>();
        }

        // The store finds its provider on first use, not while services are being built.
        private sealed class StoreClock : IStorageServerClockProvider
        {
            private readonly OurWorldHolonStore _store;
            public StoreClock(OurWorldHolonStore store) => _store = store;
            public Task<OASISResult<DateTime>> GetServerUtcNowAsync(CancellationToken cancellationToken = default)
                => _store.ServerClock.GetServerUtcNowAsync(cancellationToken);
        }
    }
}
