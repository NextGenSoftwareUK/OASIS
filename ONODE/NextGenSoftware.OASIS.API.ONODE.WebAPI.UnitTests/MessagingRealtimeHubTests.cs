using System.Security.Claims;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Hubs;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

[Collection("Messaging realtime hub")]
public class MessagingRealtimeHubTests
{
    private static ClaimsPrincipal Session(Guid avatar) =>
        new(new ClaimsIdentity(new[] { new Claim("sub", avatar.ToString("D")), new Claim("oasis_sid", Guid.NewGuid().ToString("N")), new Claim("exp", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString()) }, "test"));

    [Fact]
    public void ATokenWithoutAnExpiryGetsNoTicket()
    {
        var avatar = Guid.NewGuid();
        var noExpiry = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", avatar.ToString("D")), new Claim("oasis_sid", "s") }, "test"));

        var refused = MessagingRealtimeHub.IssueTicket(avatar, noExpiry);

        Assert.True(refused.IsError);
        Assert.Equal(MessagingRealtimeHub.TokenWithoutExpiryErrorCode, refused.ErrorCode);
        Assert.Null(refused.Result);
    }

    [Fact]
    public void Ticket_RedeemsOnce_ForTheAvatarAndSessionItWasIssuedTo()
    {
        var avatar = Guid.NewGuid();
        var session = Session(avatar);
        var ticket = MessagingRealtimeHub.IssueTicket(avatar, session);

        Assert.True(MessagingRealtimeHub.TryRedeemTicket(ticket.Result, out var redeemed, out var redeemedSession));
        Assert.Equal(avatar, redeemed);
        Assert.Same(session, redeemedSession);
        Assert.False(MessagingRealtimeHub.TryRedeemTicket(ticket.Result, out _, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-ticket")]
    public void UnknownTicket_IsRejected(string? ticket)
    {
        Assert.False(MessagingRealtimeHub.TryRedeemTicket(ticket!, out var avatar, out var session));
        Assert.Equal(Guid.Empty, avatar);
        Assert.Null(session);
    }

    [Fact]
    public void A_ticket_needs_the_requests_session()
        => Assert.True(MessagingRealtimeHub.IssueTicket(Guid.NewGuid(), null!).IsError);

    [Fact]
    public void Tickets_AreUniqueAndUnguessableLength()
    {
        var a = MessagingRealtimeHub.IssueTicket(Guid.NewGuid(), Session(Guid.NewGuid())).Result;
        var b = MessagingRealtimeHub.IssueTicket(Guid.NewGuid(), Session(Guid.NewGuid())).Result;
        Assert.NotEqual(a, b);
        Assert.True(a.Length >= 43);
    }

    [Fact]
    public void A_redeemed_ticket_frees_its_place_under_the_cap()
    {
        var avatar = Guid.NewGuid();
        var tickets = Enumerable.Range(0, MessagingRealtimeHub.MaxOutstandingTicketsPerAvatar).Select(_ => MessagingRealtimeHub.IssueTicket(avatar, Session(avatar)).Result).ToList();
        Assert.True(MessagingRealtimeHub.IssueTicket(avatar, Session(avatar)).IsError);
        Assert.True(MessagingRealtimeHub.TryRedeemTicket(tickets[0], out _, out _));
        Assert.False(MessagingRealtimeHub.IssueTicket(avatar, Session(avatar)).IsError);
    }

    [Fact]
    public async Task PublishingToAnOfflineAvatar_DoesNothingAndDoesNotThrow()
    {
        var avatar = Guid.NewGuid();
        Assert.False(MessagingRealtimeHub.IsOnline(avatar));
        await MessagingRealtimeHub.PublishAsync(avatar, new { type = "message" });
    }
}
