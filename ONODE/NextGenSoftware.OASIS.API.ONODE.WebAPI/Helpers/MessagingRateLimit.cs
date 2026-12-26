using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using System.Globalization;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>Maps the messaging send quota refusal to HTTP 429 with a Retry-After header.</summary>
    public static class MessagingRateLimit
    {
        public static OASISResult<T> Apply<T>(HttpResponse response, OASISResult<T> result)
        {
            if (result == null || !result.IsError || result.ErrorCode != MessagingManager.MessageRateLimitedErrorCode)
                return result;
            response.StatusCode = StatusCodes.Status429TooManyRequests;
            if (result.MetaData != null
                && result.MetaData.TryGetValue(MessagingManager.RetryAfterSecondsKey, out var seconds)
                && int.TryParse(System.Convert.ToString(seconds, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var wait)
                && wait > 0)
                response.Headers["Retry-After"] = wait.ToString(CultureInfo.InvariantCulture);
            return result;
        }
    }
}
