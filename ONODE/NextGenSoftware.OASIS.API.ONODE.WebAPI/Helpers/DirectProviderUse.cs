using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>
    /// Gives a controller or service a provider to call directly (for example EOSIO account lookups) without making
    /// it the node's current storage provider. Switching the current provider changes where every other request on
    /// the node reads and writes, so only an explicit, Wizard-authorised routing change may do that.
    /// </summary>
    internal static class DirectProviderUse
    {
        internal static async Task<OASISResult<IOASISStorageProvider>> GetActivatedAsync(ProviderType providerType)
        {
            var registered = await OASISBootLoader.OASISBootLoader.RegisterProviderAsync(providerType, null, false, false);
            if (registered.IsError || registered.Result == null)
                return registered;

            if (!registered.Result.IsProviderActivated)
            {
                var activated = await ProviderManager.Instance.ActivateProviderAsync(registered.Result);
                if (activated == null || activated.IsError || !activated.Result)
                    OASISErrorHandling.HandleError(ref registered,
                        activated?.Message ?? $"The {providerType} provider could not be activated.");
            }

            return registered;
        }
    }
}
