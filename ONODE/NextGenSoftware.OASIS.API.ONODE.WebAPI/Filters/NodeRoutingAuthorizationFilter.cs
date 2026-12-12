using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters
{
    /// <summary>Refuses node-wide routing changes from anyone but a Wizard, before the action runs.</summary>
    public sealed class NodeRoutingAuthorizationFilter : IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var global = context.ActionArguments.Any(argument =>
                argument.Value is bool flag ? flag && argument.Key.Equals("setGlobally", System.StringComparison.OrdinalIgnoreCase)
                    : argument.Value?.GetType().GetProperties().Any(property => property.GetIndexParameters().Length == 0 &&
                        property.Name.Equals("SetGlobally", System.StringComparison.OrdinalIgnoreCase) && property.GetValue(argument.Value) is true) == true);
            var decision = NodeRoutingGuard.Check(context.HttpContext, ProviderType.Default, global);
            if (decision != ApiSurfaceAuthorization.Decision.Allowed)
            {
                context.Result = Refusal(decision);
                return;
            }

            var executed = await next();
            if (executed.Exception is NodeRoutingDeniedException denied)
            {
                executed.ExceptionHandled = true;
                executed.Result = Refusal(denied.Decision);
            }
        }

        private static JsonResult Refusal(ApiSurfaceAuthorization.Decision decision) => new(new OASISResult<bool>(false)
        {
            IsError = true,
            ErrorCode = "NODE_ROUTING_FORBIDDEN",
            Message = ApiSurfaceAuthorization.Message(decision)
        })
        {
            StatusCode = decision == ApiSurfaceAuthorization.Decision.Unauthenticated
                ? StatusCodes.Status401Unauthorized : StatusCodes.Status403Forbidden
        };
    }
}
