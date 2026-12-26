using System;
using Grpc.Core;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Web8.WebAPI.GrpcServices
{
    /// <summary>The acting avatar of a gRPC call (the signed-in caller, never a request field) and the fixed reply for a failed call.</summary>
    internal static class Web8GrpcCaller
    {
        internal static Guid AvatarId(ServerCallContext context) => SignedInAvatarAccess.CallerAvatarId(context.GetHttpContext());

        /// <summary>Logs the exception and returns the fixed message sent to the caller.</summary>
        internal static string Failure(Exception ex, ServerCallContext context)
        {
            OASISErrorHandling.HandleError($"WEB8 gRPC {context.Method} failed: {ex}", ex);
            return ex is FormatException || ex is ArgumentException || ex is System.Text.Json.JsonException || ex is System.Xml.XmlException
                ? "The request is not valid."
                : "The request could not be processed.";
        }
    }
}
