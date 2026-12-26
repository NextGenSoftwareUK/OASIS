using System;
using Grpc.Core;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Web7.WebAPI.Grpc
{
    /// <summary>The acting avatar of a gRPC call (the signed-in caller, never a request field) and the fixed reply for a failed call.</summary>
    internal static class Web7GrpcCaller
    {
        internal const string FailureMessage = "The request could not be processed.";

        /// <summary>The fixed reply for a request whose ids or fields do not parse (the same text REST and the other layers use).</summary>
        internal const string InvalidRequestMessage = "The request is not valid.";

        internal static Guid AvatarId(ServerCallContext context) => SignedInAvatarAccess.CallerAvatarId(context.GetHttpContext());

        /// <summary>Logs the exception and returns the fixed message sent to the caller.</summary>
        internal static string Failure(Exception ex, ServerCallContext context)
        {
            OASISErrorHandling.HandleError($"WEB7 gRPC {context.Method} failed: {ex}", ex);
            return FailureMessage;
        }
    }
}
