using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>Uses the existing OASIS DNA Stripe settings, with standard deployment overrides.</summary>
    public static class SubscriptionStripeConfiguration
    {
        public static string SecretKey(IConfiguration configuration) =>
            Value(configuration, "STRIPE_SECRET_KEY", stripe => stripe.SecretKey);

        public static string WebhookSecret(IConfiguration configuration) =>
            Value(configuration, "STRIPE_WEBHOOK_SECRET", stripe => stripe.WebhookSecret);

        /// <summary>The origins a Stripe return URL may point to: the STRIPE_RETURN_ORIGINS override, else the DNA list, else the typed default.</summary>
        public static IReadOnlyList<string> AllowedReturnOrigins(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            string overrideValue = configuration["STRIPE_RETURN_ORIGINS"];
            if (!string.IsNullOrWhiteSpace(overrideValue))
                return overrideValue.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var subscription = OASISDNAManager.OASISDNA?.OASIS?.SubscriptionConfig;
            return (subscription?.AllowedReturnOrigins ?? new SubscriptionConfig().AllowedReturnOrigins).ToArray();
        }

        /// <summary>True when the URL is absolute http(s), carries no credentials and sits on an allowed origin. Relative paths pass only when allowed.</summary>
        public static bool IsAllowedReturnUrl(IConfiguration configuration, string url, bool allowRelativePath = false)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            // Tabs, line breaks and other control characters are dropped or reinterpreted by browsers ("/\t/evil.example" becomes "//evil.example"),
            // so a URL that carries one is refused before it is checked.
            if (url.Any(c => c < 0x20 || c == 0x7F)) return false;
            if (allowRelativePath && url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal) && !url.Contains('\\')) return true;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var target) || (target.Scheme != Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttp) ||
                !string.IsNullOrEmpty(target.UserInfo)) return false;
            string origin = target.GetLeftPart(UriPartial.Authority);
            return AllowedReturnOrigins(configuration).Any(allowed => string.Equals(allowed.TrimEnd('/'), origin, StringComparison.OrdinalIgnoreCase));
        }

        public static string PriceId(IConfiguration configuration, string planId)
        {
            string normalized = planId?.ToLowerInvariant();
            string setting = normalized switch
            {
                "bronze" => "STRIPE_PRICE_BRONZE",
                "silver" => "STRIPE_PRICE_SILVER",
                "gold" => "STRIPE_PRICE_GOLD",
                "enterprise" => "STRIPE_PRICE_ENTERPRISE",
                _ => null
            };
            if (setting == null) return null;
            return Value(configuration, setting, stripe => normalized switch
            {
                "bronze" => stripe.PriceBronze,
                "silver" => stripe.PriceSilver,
                "gold" => stripe.PriceGold,
                "enterprise" => stripe.PriceEnterprise,
                _ => null
            });
        }

        private static string Value(IConfiguration configuration, string overrideName,
            Func<StripeSettings, string> dnaValue)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            string value = configuration[overrideName];
            if (!string.IsNullOrWhiteSpace(value)) return value;
            var stripe = LoadedStripe(configuration);
            value = stripe == null ? null : dnaValue(stripe);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        private static StripeSettings LoadedStripe(IConfiguration configuration)
        {
            var stripe = OASISDNAManager.OASISDNA?.OASIS?.SubscriptionConfig?.Stripe;
            if (stripe != null) return stripe;
            string dnaPath = configuration[SubscriptionMongoConfiguration.DnaPathSetting];
            var loaded = string.IsNullOrWhiteSpace(dnaPath)
                ? OASISDNAManager.LoadDNA()
                : OASISDNAManager.LoadDNA(dnaPath);
            return loaded.IsError || loaded.Result == null
                ? null
                : loaded.Result.OASIS?.SubscriptionConfig?.Stripe;
        }
    }
}
