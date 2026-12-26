using System;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.Web8.WebAPI.Attributes;

namespace NextGenSoftware.OASIS.Web8.WebAPI.Controllers
{
    /// <summary>
    /// Base controller for WEB8 endpoints. The acting avatar is always the signed-in caller from the validated bearer token;
    /// an AvatarId header or query value is ignored.
    /// </summary>
    [Authorize]
    public abstract class Web8ControllerBase : ControllerBase
    {
        protected Guid AvatarId => SignedInAvatarAccess.CallerAvatarId(HttpContext);

        protected IAvatar Avatar => SignedInAvatarAccess.CallerAvatar(HttpContext);
    }
}
