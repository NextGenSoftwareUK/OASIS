using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

/// <summary>One authenticated search boundary for REST, gRPC and GraphQL.</summary>
internal static class AuthenticatedSearchExecution
{
    internal static async Task<OASISResult<ISearchResults>> ExecuteAsync(
        HttpContext context, SearchParams parameters,
        ProviderType providerType = ProviderType.Default, bool setGlobally = false)
    {
        if (parameters == null)
            return Error("OASIS_SEARCH_PARAMS_REQUIRED", "Search parameters are required.");
        if (context?.Items["Avatar"] is not IAvatar avatar || avatar.Id == Guid.Empty)
            return Error("OASIS_SEARCH_AUTHENTICATION_REQUIRED", "Sign in to search OASIS data.");

        // AvatarId identifies the caller, never an identity supplied by the request body.
        parameters.AvatarId = avatar.Id;
        // The active storage provider is shared by every request on the node: only a Wizard may switch it.
        var routing = NodeRoutingGuard.Check(context, providerType, setGlobally);
        if (routing != ApiSurfaceAuthorization.Decision.Allowed)
            return Error("NODE_ROUTING_FORBIDDEN", ApiSurfaceAuthorization.Message(routing));
        try
        {
            IOASISStorageProvider selected = null;
            if (setGlobally)
            {
                var selection = await OASISBootLoader.OASISBootLoader.GetAndActivateStorageProviderAsync(
                    providerType, null, false, true);
                if (selection == null || selection.IsError || selection.Result == null)
                    return Error(selection?.ErrorCode ?? "OASIS_SEARCH_PROVIDER_UNAVAILABLE",
                        selection?.Message ?? "The selected search provider is unavailable.");
                selected = selection.Result;
            }

            if (!AdmittedStorageManagerAcquisition.TryCreate(
                () => OASISBootLoader.OASISBootLoader.OASISDNA,
                () => selected ?? ProviderManager.Instance.CurrentStorageProvider,
                (provider, dna) => new SearchManager(provider, dna),
                out SearchManager manager, admissionOnly: false))
            {
                if (selected == null)
                {
                    var activation = await OASISBootLoader.OASISBootLoader.GetAndActivateStorageProviderAsync(
                        providerType, null, false, false);
                    if (activation == null || activation.IsError || activation.Result == null)
                        return Error(activation?.ErrorCode ?? "OASIS_SEARCH_PROVIDER_UNAVAILABLE",
                            activation?.Message ?? "The search provider is unavailable.");
                    selected = activation.Result;
                }
                manager = new SearchManager(selected, OASISBootLoader.OASISBootLoader.OASISDNA);
            }

            // Route every authenticated search through the caller-scoped projection so results are limited to
            // holons the caller may read and other avatars are reduced to their public directory fields.
            var result = await manager.SearchForCallerAsync(avatar.Id, parameters, providerType, parameters.Recursive);
            if (result == null || (!result.IsError && result.Result == null))
                return Error("OASIS_SEARCH_NO_RESULT", "The search provider returned no search result.");
            return result;
        }
        catch (Exception exception)
        {
            return new OASISResult<ISearchResults>
            {
                IsError = true, ErrorCount = 1, ErrorCode = "OASIS_SEARCH_FAILED",
                Message = "Search failed: " + exception.Message, Exception = exception
            };
        }
    }

    private static OASISResult<ISearchResults> Error(string code, string message) => new()
    {
        IsError = true, ErrorCount = 1, ErrorCode = code, Message = message
    };
}
