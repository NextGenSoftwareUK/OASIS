using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class MessagingRateLimitTests
{
    private static OASISResult<bool> Refused(string seconds)
    {
        var result = new OASISResult<bool> { IsError = true, ErrorCode = MessagingManager.MessageRateLimitedErrorCode };
        if (seconds != null) result.MetaData[MessagingManager.RetryAfterSecondsKey] = seconds;
        return result;
    }

    [Fact]
    public void ARefusedSendIs429WithRetryAfter()
    {
        var response = new DefaultHttpContext().Response;
        MessagingRateLimit.Apply(response, Refused("17"));
        Assert.Equal(StatusCodes.Status429TooManyRequests, response.StatusCode);
        Assert.Equal("17", response.Headers["Retry-After"].ToString());
    }

    [Fact]
    public void OtherErrorsAndSuccessKeepTheirStatus()
    {
        var response = new DefaultHttpContext().Response;
        MessagingRateLimit.Apply(response, new OASISResult<bool> { IsError = true, ErrorCode = "OTHER" });
        MessagingRateLimit.Apply(response, new OASISResult<bool> { Result = true });
        Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
        Assert.False(response.Headers.ContainsKey("Retry-After"));
    }

    [Fact]
    public void ARefusalWithoutAWaitIs429WithoutTheHeader()
    {
        var response = new DefaultHttpContext().Response;
        MessagingRateLimit.Apply(response, Refused(null));
        Assert.Equal(StatusCodes.Status429TooManyRequests, response.StatusCode);
        Assert.False(response.Headers.ContainsKey("Retry-After"));
    }
}
