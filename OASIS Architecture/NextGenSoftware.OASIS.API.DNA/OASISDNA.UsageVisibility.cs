using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>
    /// Usage visibility for app owners, usage warnings and app-pool pay-as-you-go. These are the node-wide defaults (on, except email);
    /// each person and each app account can override them for themselves in the portal (their choice wins over this setting). Set in OASIS_DNA.json under OASIS.UsageVisibility (on Railway edit OASIS_DNA_JSON).
    /// </summary>
    public class UsageVisibilitySettings
    {
        /// <summary>Lets avatars linked as owners of an app account open usage for ONLY that app. Admin owner assignment works regardless.</summary>
        public bool OwnerViewEnabled { get; set; } = true;
        /// <summary>Lets people and app owners choose warning thresholds and see in-portal usage alerts.</summary>
        public bool WarningsEnabled { get; set; } = true;
        /// <summary>Email usage warnings (once per threshold per month) through the existing OASIS.Email settings. Nothing is sent unless email is configured there, and anyone can opt out.</summary>
        public bool EmailEnabled { get; set; } = true;
        /// <summary>Warning thresholds (percent of the monthly limit) used until someone chooses their own.</summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<int> DefaultWarningPercents { get; set; } = new List<int> { 80, 100 };
        /// <summary>App pay-as-you-go: lets an app owner consent to a monthly cap so the pool keeps serving requests above its allowance, billed monthly to the owner\'s Stripe account. It also needs a price for the plan in app-overage-prices.json and a verified owner payment method.</summary>
        public bool AppPayAsYouGoEnabled { get; set; } = true;
    }
}
