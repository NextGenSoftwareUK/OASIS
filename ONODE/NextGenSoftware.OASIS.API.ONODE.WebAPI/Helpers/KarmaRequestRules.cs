using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>Bounds for what a karma change may carry and how much of the karma ledger one read returns.</summary>
    public static class KarmaRequestRules
    {
        // The text bounds live in Core's KarmaManager, which every surface (REST, GraphQL, gRPC, MCP) goes through; these only answer early on REST.
        public const int MaxSourceTitleLength = NextGenSoftware.OASIS.API.Core.Managers.KarmaManager.MaxSourceTitleLength;
        public const int MaxSourceDescriptionLength = NextGenSoftware.OASIS.API.Core.Managers.KarmaManager.MaxSourceDescriptionLength;
        public const int DefaultPageSize = 100;
        public const int MaxPageSize = 500;

        /// <summary>The reason a karma request is refused, or null when it is within bounds.</summary>
        public static string Check(AddRemoveKarmaToAvatarRequest request)
        {
            if (request == null) return "The request body is required.";
            if (request.KaramSourceTitle != null && request.KaramSourceTitle.Length > MaxSourceTitleLength)
                return $"The karma source title may be at most {MaxSourceTitleLength} characters.";
            if (request.KarmaSourceDesc != null && request.KarmaSourceDesc.Length > MaxSourceDescriptionLength)
                return $"The karma source description may be at most {MaxSourceDescriptionLength} characters.";
            return null;
        }

        /// <summary>One page of a ledger, newest entry first. A missing limit gives the default page; a limit is capped at the maximum.</summary>
        public static List<T> Page<T>(IEnumerable<T> oldestFirst, int? limit, int offset)
        {
            int take = Math.Clamp(limit ?? DefaultPageSize, 1, MaxPageSize);
            return (oldestFirst ?? Enumerable.Empty<T>()).Reverse().Skip(Math.Max(0, offset)).Take(take).ToList();
        }

        /// <summary>
        /// An avatar that hides its karma (privacy setting showKarma = false) shows it to nobody but itself and wizards.
        /// A missing setting means the karma is shown, as the setting's default is true.
        /// </summary>
        public static async Task<bool> IsHiddenFromAsync(Guid owner, Guid caller, bool callerIsWizard,
            Func<Guid, Task<OASISResult<Dictionary<string, object>>>> readPrivacy)
        {
            if (owner == caller || callerIsWizard) return false;
            var privacy = await readPrivacy(owner);
            if (privacy == null || privacy.IsError || privacy.Result == null || !privacy.Result.TryGetValue("showKarma", out var shown)) return false;
            return shown switch
            {
                bool flag => !flag,
                string text => bool.TryParse(text, out var parsed) && !parsed,
                System.Text.Json.JsonElement json => json.ValueKind == System.Text.Json.JsonValueKind.False,
                _ => false
            };
        }
    }
}
