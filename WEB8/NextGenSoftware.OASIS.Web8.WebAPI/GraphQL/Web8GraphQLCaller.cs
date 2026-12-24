using System;
using HotChocolate;
using HotChocolate.Resolvers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Web8.WebAPI.GraphQL
{
    /// <summary>The acting avatar of a GraphQL field (the signed-in caller; an avatarId argument may only repeat it) and the GraphQL error for a failed result.</summary>
    internal static class Web8GraphQLCaller
    {
        internal static Guid AvatarId(IHttpContextAccessor accessor) => SignedInAvatarAccess.CallerAvatarId(accessor?.HttpContext);

        /// <summary>Refuses a field whose avatarId argument names another avatar, rather than quietly acting as the caller.</summary>
        internal static FieldDelegate RefuseOtherAvatarIds(FieldDelegate next) => context =>
        {
            foreach (var argument in context.Selection.Field.Arguments)
            {
                if (argument.Name == "avatarId" && SignedInAvatarAccess.IsAnotherAvatar(
                        context.ArgumentValue<string>(argument.Name),
                        AvatarId(context.Services.GetRequiredService<IHttpContextAccessor>())))
                    throw new GraphQLException(ErrorBuilder.New()
                        .SetMessage("The avatarId sent is not the signed-in avatar. Leave it out, or send your own.")
                        .SetCode("AVATAR_ID_MISMATCH").Build());
            }

            return next(context);
        };

        internal static T Unwrap<T>(OASISResult<T> result) =>
            result.IsError
                ? throw new GraphQLException(ErrorBuilder.New()
                    .SetMessage(result.Message ?? "The request could not be processed.")
                    .SetCode(result.ErrorCode ?? "REQUEST_FAILED").Build())
                : result.Result;
    }
}
