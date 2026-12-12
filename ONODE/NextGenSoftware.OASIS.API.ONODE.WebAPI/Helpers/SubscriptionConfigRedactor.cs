using System.Text.Json;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>
    /// The subscription configuration is read from and written to the HyperDrive admin surface, but its Stripe
    /// secret key and webhook secret must never leave the node over that surface, nor be replaced through it:
    /// a leaked webhook secret lets an attacker forge Stripe webhooks, and a leaked secret key is full account
    /// access. Reads return the config with those two values blanked; writes keep whatever is already stored
    /// when the caller sends them empty, so the admin screen round-trips without ever handling the real secrets.
    /// </summary>
    public static class SubscriptionConfigRedactor
    {
        public static SubscriptionConfig WithoutSecrets(SubscriptionConfig config)
        {
            if (config == null) return null;
            var copy = Clone(config);
            copy.Stripe ??= new StripeSettings();
            copy.Stripe.SecretKey = "";
            copy.Stripe.WebhookSecret = "";
            return copy;
        }

        public static SubscriptionConfig KeepStored(SubscriptionConfig incoming, SubscriptionConfig stored)
        {
            var result = incoming ?? new SubscriptionConfig();
            result.Stripe ??= new StripeSettings();
            var storedStripe = stored?.Stripe;
            if (string.IsNullOrEmpty(result.Stripe.SecretKey)) result.Stripe.SecretKey = storedStripe?.SecretKey ?? "";
            if (string.IsNullOrEmpty(result.Stripe.WebhookSecret)) result.Stripe.WebhookSecret = storedStripe?.WebhookSecret ?? "";
            return result;
        }

        private static SubscriptionConfig Clone(SubscriptionConfig config)
            => JsonSerializer.Deserialize<SubscriptionConfig>(JsonSerializer.Serialize(config)) ?? new SubscriptionConfig();
    }
}
