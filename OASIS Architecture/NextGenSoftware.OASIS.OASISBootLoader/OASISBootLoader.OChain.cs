using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.OASISBootLoader
{
    public static partial class OASISBootLoader
    {
        /// <summary>The chain providers OCHAIN anchors to; empty while anchoring is off. Names that are not providers are left out.</summary>
        internal static IReadOnlyList<ProviderType> OChainAnchorProviders(OASISDNA dna)
        {
            var settings = dna?.OASIS?.OChain;
            if (settings?.Enabled != true || settings.Anchoring?.Enabled != true || settings.Anchoring.Providers == null) return Array.Empty<ProviderType>();
            return settings.Anchoring.Providers.Where(name => Enum.IsDefined(typeof(ProviderType), name ?? "")).Select(name => Enum.Parse<ProviderType>(name)).Distinct().ToArray();
        }

        /// <summary>
        /// Registers the anchor chains without adding them to a replication or failover list, which would copy holons to them.
        /// Each is activated when it is first used. One that fails is logged and does not stop the node: only its anchors wait.
        /// </summary>
        private static void RegisterOChainAnchorProviders(OASISDNA dna)
        {
            foreach (var type in OChainAnchorProviders(dna))
            {
                var registered = RegisterProvider(type, activateProviderIfOASISProviderBootTypeIsHot: false);
                if (registered?.Result == null || registered.IsError)
                    LoggingManager.Log($"The OCHAIN anchor provider {type} failed to register. {registered?.Message}", LogType.Error);
            }
        }
    }
}
