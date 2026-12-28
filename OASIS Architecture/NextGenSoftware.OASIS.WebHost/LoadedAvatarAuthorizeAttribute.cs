using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.WebHost
{
    /// <summary>Requires the avatar the sign-in middleware loaded (WEB7, WEB8).</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class LoadedAvatarAuthorizeAttribute : Attribute, IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context)
        {
            var avatar = context.HttpContext.Items["Avatar"] as IAvatar;
            if (avatar == null)
            {
                context.Result = new JsonResult(new { message = "Unauthorized" })
                {
                    StatusCode = StatusCodes.Status401Unauthorized
                };
            }
        }
    }
}
