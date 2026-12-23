using System;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL
{
    /// <summary>An operation that takes an avatar id acts only for the signed-in avatar: the id is checked against the request's validated avatar.</summary>
    internal static class GraphQlCaller
    {
        public static Guid Require(IHttpContextAccessor accessor, Guid claimed)
        {
            if (!AuthenticatedRequestAvatar.IsCaller(accessor?.HttpContext, claimed))
                throw new GraphQLException(ErrorBuilder.New().SetMessage("The avatar id must be the signed-in avatar.").SetCode("AVATAR_NOT_CALLER").Build());
            return claimed;
        }
    }
}
