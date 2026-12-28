using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS
{
    /// <summary>Blockscout refused a request, or cannot be called without a key. The message says what to set.</summary>
    public sealed class BlockscoutRefusedException : InvalidOperationException
    {
        public BlockscoutRefusedException(string message) : base(message) { }
    }

    /// <summary>
    /// How Blockscout is called (https://docs.blockscout.com/devs/pro-api-responses-and-routes): the PRO API on
    /// api.blockscout.com needs a key on every tier, sent as an Authorization bearer token so it never appears in a URL.
    /// </summary>
    public static class BlockscoutApi
    {
        public const string Host = "api.blockscout.com";
        public const string DefaultBaseUrl = "https://api.blockscout.com/1/api/v2";
        private const string Fix = "Set OASIS.StorageProviders.BlockscoutOASIS.ApiKey in OASIS_DNA to a key from " +
            "https://dev.blockscout.com and BaseUrl to " + DefaultBaseUrl + " (1 is the chain id).";

        /// <summary>Stops before the call when the PRO API would be asked without a key.</summary>
        /// <summary>The official REST v2 base URL for one chain, ending in a slash.</summary>
    public static string BaseUrl(long chainId) => "https://" + Host + "/" + chainId + "/api/v2/";

    /// <summary>A refusal worded for a caller-driven read, where the key comes from the connection, never the server.</summary>
    public static string CallerMessage(BlockscoutRefusedException refusal) =>
        refusal.Message.Split(" Set OASIS.")[0] + " Supply apiKey (from https://dev.blockscout.com) in the connection.";

    public static void RequireKey(Uri endpoint, string apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey) && string.Equals(endpoint.Host, Host, StringComparison.OrdinalIgnoreCase))
                throw new BlockscoutRefusedException("Blockscout needs an API key on " + Host + " and none is set. " + Fix);
        }

        public static AuthenticationHeaderValue Authorization(string apiKey) => new("Bearer", apiKey);

        /// <summary>A refusal or a challenge page becomes a message saying what to set; other failures stay HTTP errors.</summary>
        public static void EnsureAnswered(HttpResponseMessage response)
        {
            var status = response.StatusCode;
            var html = string.Equals(response.Content?.Headers.ContentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase);
            if (status is HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden)
                throw new BlockscoutRefusedException($"Blockscout refused the request (HTTP {(int)status}" +
                    (html ? ", with a web page instead of data" : "") + "). " + Fix);
            if (status == HttpStatusCode.TooManyRequests)
                throw new BlockscoutRefusedException("Blockscout rate or daily credit limit reached (HTTP 429). " +
                    "Wait for the reset or use a key with a higher limit from https://dev.blockscout.com.");
            if (html && (response.IsSuccessStatusCode || response.Headers.Contains("cf-mitigated")))
                throw new BlockscoutRefusedException($"Blockscout answered HTTP {(int)status} with a web page instead of data. " + Fix);
            response.EnsureSuccessStatusCode();
        }
    }
}
