using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters
{
    /// <summary>
    /// Refuses a request that carries a private key in its query string.
    /// </summary>
    /// <remarks>
    /// URLs are written to access logs, proxy logs and browser history, so a key sent there is exposed before the
    /// action runs. Actions marked with this attribute take the key in the JSON body only. The filter runs before
    /// model binding, so a key in the URL is refused with 400 and <see cref="ErrorCode"/> and is never read, stored
    /// or echoed back.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
    public sealed class RejectKeyInQueryStringAttribute : Attribute, IResourceFilter
    {
        /// <summary>Error code returned when a private key is sent in the query string.</summary>
        public const string ErrorCode = "PRIVATE_KEY_IN_URL";

        private static readonly string[] KeyParameterNames = { "key", "privateKey" };

        public void OnResourceExecuting(ResourceExecutingContext context)
        {
            IQueryCollection query = context.HttpContext.Request.Query;

            foreach (string name in KeyParameterNames)
            {
                if (!query.ContainsKey(name))
                    continue;

                context.Result = new BadRequestObjectResult(new OASISResult<object>
                {
                    IsError = true,
                    ErrorCode = ErrorCode,
                    Message = "Send the private key in the JSON request body, not in the URL. A key that was sent in a URL may have been logged: treat it as exposed and move its funds to a new key."
                });
                return;
            }
        }

        public void OnResourceExecuted(ResourceExecutedContext context)
        {
        }
    }
}
