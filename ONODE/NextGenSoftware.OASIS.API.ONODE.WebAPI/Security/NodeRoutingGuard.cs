using System;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// The active storage provider is shared by every request on the node, so only a Wizard may change it.
    /// Other callers may name the provider already in use, or none.
    /// </summary>
    public static class NodeRoutingGuard
    {
        public static bool IsSelection(ProviderType provider) => provider != ProviderType.Default && provider != ProviderType.None;

        public static ApiSurfaceAuthorization.Decision Check(HttpContext? context, ProviderType provider, bool setGlobally)
        {
            var changes = setGlobally ||
                (IsSelection(provider) && provider != ProviderManager.Instance.CurrentStorageProviderType?.Value);
            return changes ? ApiSurfaceAuthorization.RequireWizard(context) : ApiSurfaceAuthorization.Decision.Allowed;
        }

        public static void Demand(HttpContext? context, ProviderType provider, bool setGlobally)
        {
            var decision = Check(context, provider, setGlobally);
            if (decision != ApiSurfaceAuthorization.Decision.Allowed) throw new NodeRoutingDeniedException(decision);
        }

        public static bool IsWizard(HttpContext? context)
            => ApiSurfaceAuthorization.RequireWizard(context) == ApiSurfaceAuthorization.Decision.Allowed;
    }

    public sealed class NodeRoutingDeniedException : Exception
    {
        public NodeRoutingDeniedException(ApiSurfaceAuthorization.Decision decision)
            : base(ApiSurfaceAuthorization.Message(decision)) => Decision = decision;

        public ApiSurfaceAuthorization.Decision Decision { get; }
    }
}
