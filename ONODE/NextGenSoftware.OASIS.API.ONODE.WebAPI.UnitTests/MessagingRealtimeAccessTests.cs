using System.Net.WebSockets;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Hubs;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Live messaging sockets over a real Kestrel host: presence is only answered for avatars who share a conversation with the
/// caller, a socket ends when its sign-in session ends, and tickets and sockets per avatar are capped.
/// </summary>
[Collection("Messaging realtime hub")]
public sealed class MessagingRealtimeAccessTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private string _address = null!;
    private readonly HashSet<string> _endedSessions = new();

    public async Task InitializeAsync()
    {
        MessagingRealtimeHub.SessionCheck = (principal, avatarId, ct) =>
            Task.FromResult(!_endedSessions.Contains(principal.FindFirst("oasis_sid")?.Value ?? ""));
        MessagingRealtimeHub.SessionCheckInterval = TimeSpan.FromMilliseconds(100);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();
        _app.UseWebSockets();
        _app.UseMiddleware<MessagingWebSocketMiddleware>();
        await _app.StartAsync();
        _address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().Replace("http://", "ws://");
    }

    public async Task DisposeAsync()
    {
        MessagingRealtimeHub.SessionCheck = JwtMiddleware.SessionStillActiveAsync;
        MessagingRealtimeHub.SessionCheckInterval = TimeSpan.FromSeconds(30);
        await _app.DisposeAsync();
    }

    private static ClaimsPrincipal Session(Guid avatar, string sessionId) =>
        new(new ClaimsIdentity(new[] { new Claim("sub", avatar.ToString("D")), new Claim("oasis_sid", sessionId), new Claim("exp", DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds().ToString()) }, "test"));

    private async Task<ClientWebSocket> ConnectAsync(Guid avatar, string sessionId)
    {
        var ticket = MessagingRealtimeHub.IssueTicket(avatar, Session(avatar, sessionId));
        Assert.False(ticket.IsError, ticket.Message);
        var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri($"{_address}/ws/messaging?ticket={ticket.Result}"), CancellationToken.None);
        for (var i = 0; i < 50 && !MessagingRealtimeHub.IsOnline(avatar); i++) await Task.Delay(20);
        Assert.True(MessagingRealtimeHub.IsOnline(avatar));
        return socket;
    }

    private static MessagingRealtimeHub.ConversationPartners Partners(params Guid[] shared) =>
        (avatar, candidates) => Task.FromResult(new OASISResult<HashSet<Guid>>(candidates.Where(shared.Contains).ToHashSet()));

    [Fact]
    public async Task Presence_is_not_reported_for_an_avatar_who_shares_no_conversation_with_the_caller()
    {
        var caller = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        using var socket = await ConnectAsync(stranger, "s-stranger");

        var answer = await MessagingRealtimeHub.PresenceAsync(caller, new[] { stranger }, Partners());

        Assert.False(answer.IsError, answer.Message);
        Assert.False(answer.Result[stranger]);
    }

    // How long the partner lookup takes (and whether it can fail) must not depend on whether the avatar asked about is online.
    [Fact]
    public async Task The_partner_lookup_runs_the_same_whether_the_stranger_is_online_or_offline()
    {
        var caller = Guid.NewGuid();
        var offline = Guid.NewGuid();
        var online = Guid.NewGuid();
        using var socket = await ConnectAsync(online, "s-online-stranger");
        var lookups = new List<int>();
        MessagingRealtimeHub.ConversationPartners counting = (avatar, candidates) =>
        {
            lookups.Add(candidates.Count());
            return Task.FromResult(new OASISResult<HashSet<Guid>>(new HashSet<Guid>()));
        };

        await MessagingRealtimeHub.PresenceAsync(caller, new[] { offline }, counting);
        await MessagingRealtimeHub.PresenceAsync(caller, new[] { online }, counting);

        Assert.Equal(new[] { 1, 1 }, lookups);
    }

    [Fact]
    public async Task Presence_is_reported_for_an_online_conversation_partner()
    {
        var caller = Guid.NewGuid();
        var friend = Guid.NewGuid();
        using var socket = await ConnectAsync(friend, "s-friend");

        var answer = await MessagingRealtimeHub.PresenceAsync(caller, new[] { friend }, Partners(friend));

        Assert.True(answer.Result[friend]);
    }

    [Fact]
    public async Task A_socket_is_closed_once_its_session_has_been_ended()
    {
        var avatar = Guid.NewGuid();
        using var socket = await ConnectAsync(avatar, "s-revoked");

        _endedSessions.Add("s-revoked"); // what sign-out or revoke-all does to the session the socket was opened with
        var buffer = new byte[256];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var received = await socket.ReceiveAsync(buffer, timeout.Token);

        Assert.Equal(WebSocketMessageType.Close, received.MessageType);
        for (var i = 0; i < 50 && MessagingRealtimeHub.IsOnline(avatar); i++) await Task.Delay(20);
        Assert.False(MessagingRealtimeHub.IsOnline(avatar));
    }

    [Fact]
    public async Task A_socket_is_closed_when_the_access_token_it_was_opened_with_expires()
    {
        var avatar = Guid.NewGuid();
        var expires = DateTimeOffset.UtcNow.AddSeconds(2).ToUnixTimeSeconds().ToString();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            { new Claim("sub", avatar.ToString("D")), new Claim("oasis_sid", "s-expiring"), new Claim("exp", expires) }, "test"));
        var ticket = MessagingRealtimeHub.IssueTicket(avatar, principal);
        Assert.False(ticket.IsError, ticket.Message);
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri($"{_address}/ws/messaging?ticket={ticket.Result}"), CancellationToken.None);

        // The session itself stays live (SessionCheck is true for it); only the token's own expiry ends the socket.
        var buffer = new byte[256];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var received = await socket.ReceiveAsync(buffer, timeout.Token);

        Assert.Equal(WebSocketMessageType.Close, received.MessageType);
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, socket.CloseStatus);
    }

    [Fact]
    public void A_token_without_an_expiry_claim_has_no_expiry()
    {
        Assert.Null(MessagingRealtimeHub.TokenExpiryOf(new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", Guid.NewGuid().ToString("D")) }, "test"))));
        Assert.Null(MessagingRealtimeHub.TokenExpiryOf(null));
    }

    [Fact]
    public void Ticket_requests_beyond_the_cap_are_refused()
    {
        var avatar = Guid.NewGuid();
        for (var i = 0; i < MessagingRealtimeHub.MaxOutstandingTicketsPerAvatar; i++)
            Assert.False(MessagingRealtimeHub.IssueTicket(avatar, Session(avatar, "s-cap")).IsError);

        var refused = MessagingRealtimeHub.IssueTicket(avatar, Session(avatar, "s-cap"));

        Assert.True(refused.IsError);
        Assert.Null(refused.Result);
    }

    [Fact]
    public async Task Sockets_beyond_the_cap_are_refused()
    {
        var avatar = Guid.NewGuid();
        var open = new List<ClientWebSocket>();
        try
        {
            for (var i = 0; i < MessagingRealtimeHub.MaxSocketsPerAvatar; i++)
                open.Add(await ConnectAsync(avatar, "s-sockets"));
            var ticket = MessagingRealtimeHub.IssueTicket(avatar, Session(avatar, "s-sockets"));

            using var extra = new ClientWebSocket();
            await Assert.ThrowsAnyAsync<WebSocketException>(() => extra.ConnectAsync(new Uri($"{_address}/ws/messaging?ticket={ticket.Result}"), CancellationToken.None));
        }
        finally { foreach (var s in open) s.Dispose(); }
    }
}
