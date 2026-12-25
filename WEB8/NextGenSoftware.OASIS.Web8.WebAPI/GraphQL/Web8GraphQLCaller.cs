using System;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Web8.WebAPI.GraphQL
{
    /// <summary>The acting avatar of a GraphQL field (the signed-in caller) and the GraphQL error for a failed result.</summary>
    internal static class Web8GraphQLCaller
    {
        internal static Guid AvatarId(IHttpContextAccessor accessor) => SignedInAvatarAccess.CallerAvatarId(accessor?.HttpContext);

        internal static T Unwrap<T>(OASISResult<T> result) =>
            result.IsError
                ? throw new GraphQLException(ErrorBuilder.New()
                    .SetMessage(result.Message ?? "The request could not be processed.")
                    .SetCode(result.ErrorCode ?? "REQUEST_FAILED").Build())
                : result.Result;
    }
}
