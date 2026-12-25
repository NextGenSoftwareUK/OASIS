using Microsoft.AspNetCore.Http;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// One public account operation (register, authenticate, authenticateMfa, verifyEmail, forgotPassword, resetPassword) per
    /// HTTP request, as on REST. The per-IP rate limiter counts HTTP requests, so this makes every account operation cost one
    /// permit however many aliases or batched operations a request carries.
    /// </summary>
    public static class GraphQLAccountOperationAdmission
    {
        public const string ErrorCode = "ACCOUNT_OPERATION_LIMIT";
        public const string Message = "Send one account operation (register, authenticate, authenticateMfa, verifyEmail, forgotPassword or resetPassword) per request.";
        private const string CountKey = "OASIS.GraphQL.AccountOperations";

        /// <summary>True for the first public account operation of the request; false for every later one (and when there is no HTTP request).</summary>
        public static bool TryAdmit(HttpContext http)
        {
            if (http == null) return false;
            lock (http.Items)
            {
                int count = http.Items.TryGetValue(CountKey, out var value) && value is int previous ? previous + 1 : 1;
                http.Items[CountKey] = count;
                return count == 1;
            }
        }
    }
}
