using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// Put on every REST route that mints (or resizes a collection) at this node's cost: see
    /// <see cref="NftMintPermission"/>. Generated GraphQL and gRPC operations run the REST route, so they follow it too.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class NftMintAttribute : Attribute, IAsyncAuthorizationFilter, IResultFilter
    {
        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
                return;

            var outcome = await NftMintPermission.CheckAsync(context.HttpContext);
            if (outcome == NftMintPermission.Outcome.Allowed)
                return;

            context.Result = new JsonResult(new OASISResult<bool>(false) { IsError = true, ErrorCode = NftMintPermission.ErrorCode(outcome), Message = NftMintPermission.Message(outcome) })
            { StatusCode = NftMintPermission.StatusCode(outcome) };
        }

        // The NFT manager refuses a chain once it knows which would be used; over REST that is a 403 too.
        public void OnResultExecuting(ResultExecutingContext context)
        {
            if (context.Result is not ObjectResult { Value: { } body } result)
                return;

            result.StatusCode = body.GetType().GetProperty("ErrorCode")?.GetValue(body) as string switch
            {
                NFTManager.ChainNotOnPlanErrorCode or NFTManager.StorageNotOnPlanErrorCode => StatusCodes.Status403Forbidden,
                NFTManager.PaidMintingNotAvailableErrorCode => StatusCodes.Status503ServiceUnavailable,
                NFTManager.MintQuantityOutOfRangeErrorCode => StatusCodes.Status400BadRequest,
                _ => result.StatusCode
            };
        }

        public void OnResultExecuted(ResultExecutedContext context) { }
    }
}
