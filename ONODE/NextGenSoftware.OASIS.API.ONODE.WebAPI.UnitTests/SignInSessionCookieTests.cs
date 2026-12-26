using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Security.Mfa;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The password and DID sign-ins set the refresh cookie only when a session was issued. An avatar with a second sign-in
/// step gets a token-free challenge first, which must come back to the client as it is, not fail for want of a token.
/// </summary>
public sealed class SignInSessionCookieTests
{
    [Fact]
    public void A_pending_second_step_sets_no_cookie_and_does_not_fail()
    {
        var context = new DefaultHttpContext();
        var challenge = new CoreAvatar
        {
            Id = Guid.NewGuid(),
            MetaData = new Dictionary<string, object> { [AvatarSecondFactor.RequiredKey] = true, [AvatarSecondFactor.ChallengeKey] = "challenge" }
        };

        AvatarAuthController.SetSessionCookieWhenIssued(context, challenge);

        Assert.Equal(0, context.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public void An_issued_session_sets_the_http_only_refresh_cookie()
    {
        var context = new DefaultHttpContext();

        AvatarAuthController.SetSessionCookieWhenIssued(context, new CoreAvatar { Id = Guid.NewGuid(), RefreshToken = "issued-refresh" });

        string cookie = Assert.Single(context.Response.Headers.SetCookie)!;
        Assert.StartsWith("refreshToken=issued-refresh", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }
}
