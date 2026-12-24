using System;
using HotChocolate;
using HotChocolate.Resolvers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Web7.WebAPI.GraphQL
{
    /// <summary>The acting avatar of a GraphQL field (the signed-in caller; an avatarId argument may only repeat it) and the GraphQL error for a failed result.</summary>
    internal static class Web7GraphQLCaller
    {
        internal const string IgnoredAvatarIdReason = "Not needed: the signed-in avatar from the bearer token is the acting avatar. Sending another avatar's id is refused.";

        internal static Guid AvatarId(IHttpContextAccessor accessor) => SignedInAvatarAccess.CallerAvatarId(accessor?.HttpContext);

        /// <summary>Refuses a field whose avatarId argument names another avatar, rather than quietly acting as the caller.</summary>
        internal static FieldDelegate RefuseOtherAvatarIds(FieldDelegate next) => context =>
        {
            foreach (var argument in context.Selection.Field.Arguments)
            {
                if (argument.Name == "avatarId" && SignedInAvatarAccess.IsAnotherAvatar(
                        context.ArgumentValue<string>(argument.Name),
                        AvatarId(context.Services.GetRequiredService<IHttpContextAccessor>())))
                    throw Error("The avatarId sent is not the signed-in avatar. Leave it out, or send your own.", "AVATAR_ID_MISMATCH");
            }

            return next(context);
        };

        internal static Guid ParseId(string value, string argument) =>
            Guid.TryParse(value, out Guid id) ? id : throw Error($"{argument} must be a valid GUID.", "INVALID_ARGUMENT");

        internal static T Unwrap<T>(OASISResult<T> result) =>
            result.IsError ? throw Error(result.Message ?? "The request could not be processed.", result.ErrorCode ?? "REQUEST_FAILED") : result.Result;

        internal static GraphQLException Error(string message, string code) =>
            new GraphQLException(ErrorBuilder.New().SetMessage(message).SetCode(code).Build());
    }
}
