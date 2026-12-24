using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters
{
    /// <summary>
    /// Refuses a request that carries a private key, WIF or recovery phrase in its query string.
    /// </summary>
    /// <remarks>
    /// URLs are written to access logs, proxy logs and browser history, so a key sent there is exposed before the
    /// action runs. Actions marked with this attribute take the key in the JSON body only. The filter runs before
    /// model binding, so a key in the URL is refused with 400 and <see cref="ErrorCode"/> and is never read, stored
    /// or echoed back. Parameter names are compared without case, hyphens or underscores, so <c>privateKey</c>,
    /// <c>private_key</c> and <c>PRIVATE-KEY</c> are all refused, as are <c>key</c>, <c>wif</c>, <c>seed</c>,
    /// <c>mnemonic</c>, <c>secretPhrase</c>, recovery phrases and any name containing one of those.
    /// Only the key-carrying actions use this attribute, so ordinary <c>key</c> parameters elsewhere (metadata or
    /// data keys) are unaffected. An action whose body field for the key has a general name (for example
    /// <c>providerKey</c>, <c>source</c> or <c>data</c>) names it in the constructor, so that name is refused too.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
    public sealed class RejectKeyInQueryStringAttribute : Attribute, IResourceFilter
    {
        /// <summary>Error code returned when a private key is sent in the query string.</summary>
        public const string ErrorCode = "PRIVATE_KEY_IN_URL";

        // Compared after removing case, hyphens, underscores and other separators.
        private static readonly HashSet<string> KeyParameterNames = new(StringComparer.Ordinal)
        {
            "key", "privatekey", "privkey", "wif", "seed", "seedwords", "mnemonic", "secret", "secretkey", "passphrase"
        };

        private static readonly string[] KeyParameterNameParts =
        {
            "privatekey", "privkey", "privatewif", "mnemonic", "seedphrase", "secretphrase", "secretrecovery",
            "recoveryphrase", "recoverywords"
        };

        private readonly HashSet<string> _actionKeyFieldNames;

        /// <summary>Refuses key material in the query string.</summary>
        /// <param name="actionKeyFieldNames">The action's own body field names that carry the key, such as
        /// <c>providerKey</c>; these are refused in the query string as well.</param>
        public RejectKeyInQueryStringAttribute(params string[] actionKeyFieldNames)
        {
            _actionKeyFieldNames = new HashSet<string>((actionKeyFieldNames ?? Array.Empty<string>()).Select(Normalize), StringComparer.Ordinal);
        }

        public void OnResourceExecuting(ResourceExecutingContext context)
        {
            IQueryCollection query = context.HttpContext.Request.Query;

            if (!query.Keys.Any(name => IsKeyMaterialName(name) || _actionKeyFieldNames.Contains(Normalize(name))))
                return;

            context.Result = new BadRequestObjectResult(new OASISResult<object>
            {
                IsError = true,
                ErrorCode = ErrorCode,
                Message = "Send the private key or recovery phrase in the JSON request body, not in the URL. A key that was sent in a URL may have been logged: treat it as exposed and move its funds to a new key."
            });
        }

        internal static bool IsKeyMaterialName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            string normalized = Normalize(name);
            return KeyParameterNames.Contains(normalized) || KeyParameterNameParts.Any(normalized.Contains);
        }

        private static string Normalize(string name) =>
            new string((name ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        public void OnResourceExecuted(ResourceExecutedContext context)
        {
        }
    }
}
