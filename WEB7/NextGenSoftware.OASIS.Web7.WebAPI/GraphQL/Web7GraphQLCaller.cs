using System;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Web7.WebAPI.GraphQL
{
    /// <summary>The acting avatar of a GraphQL field (the signed-in caller, never an argument) and the GraphQL error for a failed result.</summary>
    internal static class Web7GraphQLCaller
    {
        internal const string IgnoredAvatarIdReason = "Ignored: the signed-in avatar from the bearer token is always the acting avatar.";

        internal static Guid AvatarId(IHttpContextAccessor accessor) => SignedInAvatarAccess.CallerAvatarId(accessor?.HttpContext);

        internal static Guid ParseId(string value, string argument) =>
            Guid.TryParse(value, out Guid id) ? id : throw Error($"{argument} must be a valid GUID.", "INVALID_ARGUMENT");

        internal static T Unwrap<T>(OASISResult<T> result) =>
            result.IsError ? throw Error(result.Message ?? "The request could not be processed.", result.ErrorCode ?? "REQUEST_FAILED") : result.Result;

        internal static GraphQLException Error(string message, string code) =>
            new GraphQLException(ErrorBuilder.New().SetMessage(message).SetCode(code).Build());
    }
}
