using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services
{
    /// <summary>The host starts only on its primary storage provider (the first in AutoFailOverProviders).
    /// Failover still applies to a running host.</summary>
    public static class PrimaryStorageStartupCheck
    {
        public static void Require(ProviderType? active, IReadOnlyList<ProviderType> providers, string reason)
        {
            if (providers == null || providers.Count == 0)
                throw new InvalidOperationException("No storage provider is configured in AutoFailOverProviders.");
            if (active != providers[0])
                throw new InvalidOperationException(
                    $"The primary storage provider {providers[0]} did not activate at start-up (active: {active?.ToString() ?? "none"}). {reason}");
        }
    }
}
