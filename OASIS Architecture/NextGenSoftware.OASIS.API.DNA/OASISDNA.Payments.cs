namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>
    /// Stripe payment integration settings — lives under OASISDNA.OASIS.SubscriptionConfig.Stripe.
    /// Environment variables always override these values at runtime.
    /// Use these fields for local development only — never commit real keys.
    /// Env vars: STRIPE_SECRET_KEY, STRIPE_PUBLISHABLE_KEY, STRIPE_WEBHOOK_SECRET,
    ///           STRIPE_PRICE_BRONZE, STRIPE_PRICE_SILVER, STRIPE_PRICE_GOLD, STRIPE_PRICE_ENTERPRISE.
    /// Get Price IDs from: Stripe Dashboard → Products → your plan → Pricing → copy price_xxx.
    /// </summary>
    public class StripeSettings
    {
        /// <summary>Secret key (or secret access key) the Stripe provider authenticates with. Secret: set per environment; never commit a real value.</summary>
        public string SecretKey { get; set; } = "";
        /// <summary>Stripe publishable key used by the browser.</summary>
        public string PublishableKey { get; set; } = "";
        /// <summary>Signing secret of the Stripe webhook. Secret: set per environment; never commit a real value.</summary>
        public string WebhookSecret { get; set; } = "";
        /// <summary>Stripe price id of the Bronze plan.</summary>
        public string PriceBronze { get; set; } = "";
        /// <summary>Stripe price id of the Silver plan.</summary>
        public string PriceSilver { get; set; } = "";
        /// <summary>Stripe price id of the Gold plan.</summary>
        public string PriceGold { get; set; } = "";
        /// <summary>Stripe price id of the Enterprise plan.</summary>
        public string PriceEnterprise { get; set; } = "";
    }
}
