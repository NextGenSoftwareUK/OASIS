using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Core.Interceptors;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>Applies <see cref="ApiSurfaceAuthorization"/> to every gRPC call.</summary>
    public sealed class OASISGrpcAuthorizationInterceptor : Interceptor
    {
        /// <summary>Public and avatar methods may not change the provider every other request uses.</summary>
        private static void AuthorizeRouting(object request, ServerCallContext context)
        {
            if (request is not Google.Protobuf.IMessage message) return;
            var fields = message.Descriptor.Fields.InDeclarationOrder();
            var global = false;
            var provider = ProviderType.Default;
            foreach (var field in fields)
            {
                if (field.Name == "set_globally" && field.Accessor.GetValue(message) is true) global = true;
                if (field.Name == "provider_type" && field.Accessor.GetValue(message) is string name &&
                    System.Enum.TryParse<ProviderType>(name, true, out var parsed)) provider = parsed;
            }
            Refuse(NodeRoutingGuard.Check(context.GetHttpContext(), provider, global));
        }

        private static void Refuse(ApiSurfaceAuthorization.Decision decision, string? method = null)
        {
            if (decision == ApiSurfaceAuthorization.Decision.Allowed) return;
            throw new RpcException(new Status(
                decision == ApiSurfaceAuthorization.Decision.Unauthenticated ? StatusCode.Unauthenticated : StatusCode.PermissionDenied,
                ApiSurfaceAuthorization.Message(decision)));
        }

        private static void Authorize(ServerCallContext context)
        {
            if (ApiSurfaceAuthorization.PublicGrpcMethods.Contains(context.Method)) return;
            var http = context.GetHttpContext();
            var decision = ApiSurfaceAuthorization.AvatarGrpcMethods.Contains(context.Method)
                ? ApiSurfaceAuthorization.RequireAvatar(http)
                : ApiSurfaceAuthorization.RequireWizard(http);
            Refuse(decision, context.Method);
        }

        private static async Task AuthorizeUnaryAsync(ServerCallContext context)
        {
            if (!ApiSurfaceAuthorization.NftMintGrpcMethods.Contains(context.Method))
            {
                Authorize(context);
                return;
            }

            var outcome = await NftMintPermission.CheckAsync(context.GetHttpContext());
            if (outcome == NftMintPermission.Outcome.Allowed) return;
            throw new RpcException(new Status(outcome switch
            {
                NftMintPermission.Outcome.Unauthenticated => StatusCode.Unauthenticated,
                NftMintPermission.Outcome.PlanUnavailable or NftMintPermission.Outcome.NotYetAvailable => StatusCode.Unavailable,
                _ => StatusCode.PermissionDenied
            }, NftMintPermission.Message(outcome)));
        }

        public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(TRequest request, ServerCallContext context,
            UnaryServerMethod<TRequest, TResponse> continuation)
        {
            await AuthorizeUnaryAsync(context);
            AuthorizeRouting(request, context);
            return await WithoutSavedKeys(continuation(request, context));
        }

        private static async Task<TResponse> WithoutSavedKeys<TResponse>(Task<TResponse> call)
        {
            var response = await call;
            if (response is Google.Protobuf.IMessage message) SavedProviderKeyReplies.Remove(message);
            return response;
        }

        public override Task<TResponse> ClientStreamingServerHandler<TRequest, TResponse>(IAsyncStreamReader<TRequest> requestStream,
            ServerCallContext context, ClientStreamingServerMethod<TRequest, TResponse> continuation)
        {
            Authorize(context);
            return continuation(requestStream, context);
        }

        public override Task ServerStreamingServerHandler<TRequest, TResponse>(TRequest request, IServerStreamWriter<TResponse> responseStream,
            ServerCallContext context, ServerStreamingServerMethod<TRequest, TResponse> continuation)
        {
            Authorize(context);
            AuthorizeRouting(request, context);
            return continuation(request, responseStream, context);
        }

        public override Task DuplexStreamingServerHandler<TRequest, TResponse>(IAsyncStreamReader<TRequest> requestStream,
            IServerStreamWriter<TResponse> responseStream, ServerCallContext context, DuplexStreamingServerMethod<TRequest, TResponse> continuation)
        {
            Authorize(context);
            return continuation(requestStream, responseStream, context);
        }
    }
}
