using System.Threading.Tasks;
using HotChocolate;
using HotChocolate.Resolvers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// Applies <see cref="ApiSurfaceAuthorization"/> to every root Query/Mutation field. Nested fields are covered by
    /// their root field; introspection fields stay public. The public account fields are admitted once per HTTP request
    /// (<see cref="GraphQLAccountOperationAdmission"/>).
    /// </summary>
    public sealed class OASISGraphQLAuthorizationMiddleware
    {
        private readonly FieldDelegate _next;

        public OASISGraphQLAuthorizationMiddleware(FieldDelegate next) => _next = next;

        public async ValueTask InvokeAsync(IMiddlewareContext context)
        {
            var fieldName = context.Selection.Field.Name;
            if (context.Path.Parent.IsRoot && ApiSurfaceAuthorization.PublicGraphQLRootFields.Contains(fieldName) &&
                !GraphQLAccountOperationAdmission.TryAdmit(context.Services.GetRequiredService<IHttpContextAccessor>().HttpContext))
            {
                context.ReportError(ErrorBuilder.New()
                    .SetMessage(GraphQLAccountOperationAdmission.Message)
                    .SetCode(GraphQLAccountOperationAdmission.ErrorCode)
                    .SetPath(context.Path)
                    .Build());
                context.Result = null;
                return;
            }

            if (context.Path.Parent.IsRoot && !fieldName.StartsWith("__") &&
                !ApiSurfaceAuthorization.PublicGraphQLRootFields.Contains(fieldName))
            {
                var http = context.Services.GetRequiredService<IHttpContextAccessor>().HttpContext;
                var decision = ApiSurfaceAuthorization.AvatarGraphQLRootFields.Contains(fieldName)
                    ? ApiSurfaceAuthorization.RequireAvatar(http)
                    : ApiSurfaceAuthorization.RequireWizard(http);
                if (decision != ApiSurfaceAuthorization.Decision.Allowed)
                {
                    context.ReportError(ErrorBuilder.New()
                        .SetMessage(ApiSurfaceAuthorization.Message(decision, fieldName))
                        .SetCode(decision == ApiSurfaceAuthorization.Decision.Unauthenticated ? "AUTH_NOT_AUTHENTICATED" : "AUTH_NOT_AUTHORIZED")
                        .SetPath(context.Path)
                        .Build());
                    context.Result = null;
                    return;
                }
            }

            await _next(context);
        }
    }
}
