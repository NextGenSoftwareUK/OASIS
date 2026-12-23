using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.DNA;

/// <summary>OLAND commerce configuration. Secrets belong in deployed DNA/secret configuration, never source control.</summary>
public sealed class OLandCommerceSettings
{
    /// <summary>Turns this section on or off.</summary>
    public bool Enabled { get; set; }
    /// <summary>Most parcels one order may contain (1 to 1024).</summary>
    public int MaximumParcelsPerOrder { get; set; } = 1024;
    /// <summary>How often, in seconds, paid orders are checked for fulfilment.</summary>
    public int FulfilmentPollSeconds { get; set; } = 10;
    /// <summary>How long, in minutes, a quote stays valid (1 to 60).</summary>
    public int QuoteMinutes { get; set; } = 10;
    /// <summary>How long, in minutes, a checkout session stays open.</summary>
    public int CheckoutMinutes { get; set; } = 30;
    /// <summary>Name of the database OLand commerce data is stored in. It must be the environment database named in this DNA.</summary>
    public string MongoDatabase { get; set; } = "oasis_oland";
    /// <summary>Signing secret of the Stripe webhook for OLand payments. Secret: set per environment; never commit a real value.</summary>
    public string StripeWebhookSecret { get; set; }
    /// <summary>Public https base URL of the OASIS API used in OLand order links.</summary>
    public string PublicApiBaseUrl { get; set; }
    /// <summary>URL buyers return to after a successful payment.</summary>
    public string SuccessUrl { get; set; }
    /// <summary>URL buyers return to after cancelling a payment.</summary>
    public string CancelUrl { get; set; }
    /// <summary>CoinGecko demo API key used for exchange rates; when empty a keyless client is used. Secret: set per environment; never commit a real value.</summary>
    public string CoinGeckoDemoApiKey { get; set; }
    public Dictionary<string, OLandChainSettings> Chains { get; set; } = new();
}

public sealed class OLandChainSettings
{
    public string NftStandard { get; set; }
    public string ChainId { get; set; }
    public string TreasuryAddress { get; set; }
    public string NativeSymbol { get; set; }
    public string NativeAmountUnit { get; set; }
    public int NativeDecimals { get; set; }
    /// <summary>Enable only after the provider's exact applied transfer and finality evidence is verified.</summary>
    public bool NativePaymentEvidenceEnabled { get; set; }
}
