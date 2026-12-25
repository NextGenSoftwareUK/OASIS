using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Stripe;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed class SubscriptionPlanDefinition
{
    public string Id { get; set; }
    public string Name { get; set; }
    public decimal PriceMonthly { get; set; }
    public decimal Price => PriceMonthly;
    public decimal Amount => PriceMonthly;
    public string Interval { get; set; } = "month";
    public string Currency { get; set; } = "GBP";
    public string[] Features { get; set; }
    public bool IsContactSales { get; set; }
    public int MaxRequestsPerMonth { get; set; }
    public int MaxStorageGB { get; set; }
    /// <summary>The storage allowance in MB (-1 unlimited); holds amounts under a GB, which MaxStorageGB cannot.</summary>
    public int MaxStorageMB => MaxStorageGB < 0 ? -1 : Id == "free" ? 100 : MaxStorageGB * 1024;
    /// <summary>Monthly mint limits; null until the limits are switched on.</summary>
    public int? MonthlyNormalMints { get; set; }
    public int? MonthlyCompressedMints { get; set; }
    public string SupportLevel { get; set; }
}

public record SubscriptionPlanPrice(decimal Amount, string Currency, string Interval);
public interface ISubscriptionPlanPriceReader
{
    Task<SubscriptionPlanPrice> GetAsync(string planId, CancellationToken cancellationToken);
}

public sealed class StripeSubscriptionPlanPriceReader : ISubscriptionPlanPriceReader
{
    private static readonly TimeSpan CataloguePriceLifetime = TimeSpan.FromSeconds(30);
    /// <summary>A failed price lookup is remembered this long, so a public caller cannot turn every request into a Stripe call.</summary>
    private static readonly TimeSpan CatalogueFailureLifetime = TimeSpan.FromSeconds(15);
    private readonly IConfiguration _configuration;
    private readonly Func<string, IStripeClient> _createClient;
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, PriceSlot> _slots = new(StringComparer.OrdinalIgnoreCase);

    public StripeSubscriptionPlanPriceReader(IConfiguration configuration)
        : this(configuration, secret => new StripeClient(secret), TimeProvider.System) { }

    internal StripeSubscriptionPlanPriceReader(IConfiguration configuration, Func<string, IStripeClient> createClient, TimeProvider clock)
    {
        _configuration = configuration;
        _createClient = createClient;
        _clock = clock;
    }

    public async Task<SubscriptionPlanPrice> GetAsync(string planId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(SubscriptionStripeConfiguration.PriceId(_configuration, planId)))
            throw new InvalidOperationException($"Stripe key and existing price ID are required for plan '{planId}'.");

        var slot = _slots.GetOrAdd(planId, _ => new PriceSlot());
        await slot.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string secret = SubscriptionStripeConfiguration.SecretKey(_configuration);
            string id = SubscriptionStripeConfiguration.PriceId(_configuration, planId);
            if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(id))
                throw new InvalidOperationException($"Stripe key and existing price ID are required for plan '{planId}'.");
            string accountKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
            if (slot.Cached is { } cached && cached.AccountKey == accountKey && cached.PriceId == id && cached.ExpiresAt > _clock.GetUtcNow())
                return cached.Value;

            if (slot.FailedUntil > _clock.GetUtcNow())
                throw new InvalidOperationException("Subscription prices are temporarily unavailable.");
            Price price;
            try
            {
                price = await new PriceService(_createClient(secret)).GetAsync(id, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (StripeException)
            {
                slot.FailedUntil = _clock.GetUtcNow().Add(CatalogueFailureLifetime);
                throw;
            }
            if (!price.Active || price.Recurring?.Interval != "month" || price.Recurring.IntervalCount != 1 || price.UnitAmount == null)
                throw new InvalidOperationException($"The configured Stripe price for '{planId}' must be active, fixed, and monthly.");

            var value = new SubscriptionPlanPrice(StripeAmount.FromMinorUnits(price.UnitAmount.Value, price.Currency),
                price.Currency.ToUpperInvariant(), price.Recurring.Interval);
            slot.Cached = new CachedPrice(accountKey, id, _clock.GetUtcNow().Add(CataloguePriceLifetime), value);
            return value;
        }
        finally
        {
            slot.Gate.Release();
        }
    }

    private sealed class PriceSlot
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public CachedPrice Cached { get; set; }
        public DateTimeOffset FailedUntil { get; set; }
    }

    private sealed record CachedPrice(string AccountKey, string PriceId, DateTimeOffset ExpiresAt, SubscriptionPlanPrice Value);
}

public static class StripeAmount
{
    private static readonly HashSet<string> ZeroDecimal = new(StringComparer.OrdinalIgnoreCase)
        { "bif", "clp", "djf", "gnf", "jpy", "kmf", "krw", "mga", "pyg", "rwf", "vnd", "vuv", "xaf", "xof", "xpf" };
    private static readonly HashSet<string> ThreeDecimal = new(StringComparer.OrdinalIgnoreCase)
        { "bhd", "jod", "kwd", "omr", "tnd" };
    public static decimal FromMinorUnits(long amount, string currency)
    {
        if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3 || amount < 0)
            throw new ArgumentException("A nonnegative amount and three-letter Stripe currency are required.");
        return amount / (ZeroDecimal.Contains(currency) ? 1m : ThreeDecimal.Contains(currency) ? 1000m : 100m);
    }
}

public sealed class SubscriptionPlanCatalogue(ISubscriptionPlanPriceReader prices, Func<NextGenSoftware.OASIS.API.DNA.MintLimitsConfig> mintLimits = null)
{
    private readonly Func<NextGenSoftware.OASIS.API.DNA.MintLimitsConfig> _mintLimits = mintLimits
        ?? (() => NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.SubscriptionConfig?.MintLimits);
    public static IReadOnlyList<SubscriptionPlanDefinition> Definitions { get; } = new[]
    {
        new SubscriptionPlanDefinition { Id="free", Name="Free", Features=new[]{"30,000 API requests/month", "100 MB storage", "Community support"}, MaxRequestsPerMonth=30000, MaxStorageGB=0, SupportLevel="Community" },
        new SubscriptionPlanDefinition { Id="bronze", Name="Bronze", Features=new[]{"300,000 API requests/month", "1 GB storage", "Community support", "Basic analytics"}, MaxRequestsPerMonth=300000, MaxStorageGB=1, SupportLevel="Community" },
        new SubscriptionPlanDefinition { Id="silver", Name="Silver", Features=new[]{"3,000,000 API requests/month", "10 GB storage", "Email support", "Priority processing", "Advanced analytics"}, MaxRequestsPerMonth=3000000, MaxStorageGB=10, SupportLevel="Email" },
        new SubscriptionPlanDefinition { Id="gold", Name="Gold", Features=new[]{"30,000,000 API requests/month", "100 GB storage", "Priority support", "Advanced analytics", "Custom integrations", "SLA guarantee"}, MaxRequestsPerMonth=30000000, MaxStorageGB=100, SupportLevel="Priority" },
        new SubscriptionPlanDefinition { Id="enterprise", Name="Enterprise", IsContactSales=true, Features=new[]{"Unlimited API requests", "Unlimited storage", "Dedicated support", "SLA & SSO", "On-premise deployment", "Custom contracts"}, MaxRequestsPerMonth=-1, MaxStorageGB=-1, SupportLevel="Dedicated" }
    };

    /// <summary>The plan's features plus its monthly AI allowance, taken from the enforced policy so the portal can't advertise a different number.</summary>
    private static string[] FeaturesFor(SubscriptionPlanDefinition definition)
    {
        decimal budget = new SubscriptionUsagePolicyProvider().GetPolicy(definition.Id, 0).MonthlyBudgetUsd;
        return budget > 0
            ? definition.Features.Append(FormattableString.Invariant($"${budget:0.##} AI usage/month included")).ToArray()
            : definition.Features.ToArray();
    }

    public Task<SubscriptionPlanDefinition[]> GetAllAsync(CancellationToken ct = default) =>
        Task.WhenAll(Definitions.Select(async definition =>
        {
            var result = new SubscriptionPlanDefinition
            {
                Id=definition.Id, Name=definition.Name, Features=FeaturesFor(definition), IsContactSales=definition.IsContactSales,
                MaxRequestsPerMonth=definition.MaxRequestsPerMonth, MaxStorageGB=definition.MaxStorageGB, SupportLevel=definition.SupportLevel
            };
            if (_mintLimits() is { } limits)
            {
                var limit = definition.Id switch
                {
                    "bronze" => limits.Bronze, "silver" => limits.Silver, "gold" => limits.Gold, "enterprise" => limits.Enterprise, _ => limits.Free
                };
                result.MonthlyNormalMints = limit.Normal; result.MonthlyCompressedMints = limit.Compressed;
                // Every plan screen lists Features, so they all say this the same way.
                if (definition.IsContactSales)
                    result.Features = result.Features.Append("NFT minting limits by contract").ToArray();
                else if (limit.Compressed > 0 || limit.Normal > 0)
                    result.Features = result.Features.Append(System.FormattableString.Invariant(
                        $"{limit.Compressed:#,0} compressed and {limit.Normal:#,0} normal NFTs a month"))
                        .Append("A mint that fails before anything is sent is not counted; one whose outcome is unknown counts until the month ends")
                        .ToArray();
            }
            if (definition.Id != "free" && !definition.IsContactSales)
            {
                var price = await prices.GetAsync(definition.Id, ct);
                result.PriceMonthly=price.Amount; result.Currency=price.Currency; result.Interval=price.Interval;
            }
            return result;
        }));
}
