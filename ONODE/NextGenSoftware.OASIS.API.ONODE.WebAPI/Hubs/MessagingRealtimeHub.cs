using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using WS = System.Net.WebSockets.WebSocket;
using WebSocketMessageType = System.Net.WebSockets.WebSocketMessageType;
using WebSocketState = System.Net.WebSockets.WebSocketState;
using WebSocketException = System.Net.WebSockets.WebSocketException;
using WebSocketCloseStatus = System.Net.WebSockets.WebSocketCloseStatus;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Hubs;

/// <summary>
/// Real-time push for messaging over native WebSockets at <c>/ws/messaging?ticket=...</c>.
/// A browser cannot send an Authorization header on a WebSocket, and a bearer token must not travel in a URL,
/// so the client first calls <c>POST api/messaging/realtime-ticket</c> (authenticated) and connects with the
/// returned single-use, 30-second ticket.
/// <para>
/// A ticket carries the sign-in session of the request that asked for it (the validated bearer token's claims, which name
/// the session). While the socket is open that session is checked again every <see cref="SessionCheckInterval"/> with the
/// same check every bearer request passes, so signing out, ending all sessions or a password reset closes the socket on
/// every instance. An avatar holds at most <see cref="MaxOutstandingTicketsPerAvatar"/> unused tickets and
/// <see cref="MaxSocketsPerAvatar"/> open sockets.
/// </para>
/// Push reaches sockets connected to THIS server instance. Clients catch up on anything they missed (another
/// instance, a dropped socket, being offline) with the durable <c>api/messaging/sync</c> cursor, which is the
/// source of truth; push only makes delivery immediate.
/// </summary>
public static class MessagingRealtimeHub
{
    public const int MaxOutstandingTicketsPerAvatar = 5;
    public const int MaxSocketsPerAvatar = 10;
    public const string TicketLimitErrorCode = "MESSAGING_REALTIME_TICKET_LIMIT";

    private static readonly TimeSpan TicketLifetime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan TypingInterval = TimeSpan.FromSeconds(1);
    private const int MaxClientFrameBytes = 4096;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Which of <c>candidates</c> share a conversation with the avatar (see <see cref="MessagingManager.GetConversationPartnersAmongAsync"/>).</summary>
    public delegate Task<OASISResult<HashSet<Guid>>> ConversationPartners(Guid avatarId, IReadOnlyCollection<Guid> candidates);

    /// <summary>Whether a socket's sign-in session is still live; the same decision the bearer check makes on every request.</summary>
    internal static Func<ClaimsPrincipal, Guid, CancellationToken, Task<bool>> SessionCheck = JwtMiddleware.SessionStillActiveAsync;

    /// <summary>How often an open socket's session is checked again.</summary>
    internal static TimeSpan SessionCheckInterval = TimeSpan.FromSeconds(30);

    private sealed class Ticket
    {
        public string Value;
        public Guid AvatarId;
        public ClaimsPrincipal Session;
        public DateTime ExpiresUtc;
    }

    private sealed class Connection
    {
        public WS Socket;
        public readonly SemaphoreSlim SendLock = new(1, 1);
        public DateTime LastTypingUtc;
    }

    // Tickets all live for TicketLifetime, so the order they were issued in is the order they expire in: expired ones are
    // always at the front of the queue and are removed from there, never by scanning every ticket.
    private static readonly object TicketGate = new();
    private static readonly Dictionary<string, Ticket> Tickets = new(StringComparer.Ordinal);
    private static readonly Queue<Ticket> TicketsByExpiry = new();
    private static readonly Dictionary<Guid, int> OutstandingTickets = new();

    private static readonly object ConnectionGate = new();
    private static readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, Connection>> Connections = new();
    private static int _subscribed;

    /// <summary>Hooks the manager's events once. Idempotent; called before any socket can exist.</summary>
    public static void EnsureSubscribed(MessagingManager manager)
    {
        if (Interlocked.Exchange(ref _subscribed, 1) == 1) return;
        manager.MessageStored += (message, recipients) => _ = PublishMessageAsync(message, recipients);
        manager.ReceiptsChanged += (message, byAvatarId, state) => _ = PublishReceiptAsync(message, byAvatarId, state);
    }

    /// <summary>
    /// A single-use ticket for the avatar, bound to <paramref name="session"/> (the validated bearer token of the request).
    /// Refused with <see cref="TicketLimitErrorCode"/> while the avatar already holds <see cref="MaxOutstandingTicketsPerAvatar"/> unused tickets.
    /// </summary>
    public static OASISResult<string> IssueTicket(Guid avatarId, ClaimsPrincipal session)
    {
        if (avatarId == Guid.Empty || session == null)
            return new OASISResult<string> { IsError = true, Message = "A signed-in avatar and its session are required." };
        // A token with no expiry would keep its socket open for ever, so no ticket is issued for it.
        if (TokenExpiryOf(session) == null)
            return new OASISResult<string> { IsError = true, ErrorCode = TokenWithoutExpiryErrorCode, Message = "The session token has no expiry, so it cannot open a realtime socket." };
        var now = DateTime.UtcNow;
        lock (TicketGate)
        {
            RemoveExpiredTickets(now);
            OutstandingTickets.TryGetValue(avatarId, out var outstanding);
            if (outstanding >= MaxOutstandingTicketsPerAvatar)
                return new OASISResult<string>
                {
                    IsError = true, ErrorCode = TicketLimitErrorCode,
                    Message = $"At most {MaxOutstandingTicketsPerAvatar} unused realtime tickets at a time; use one or wait {TicketLifetime.TotalSeconds:0} seconds."
                };
            var value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var ticket = new Ticket { Value = value, AvatarId = avatarId, Session = session, ExpiresUtc = now + TicketLifetime };
            Tickets[value] = ticket;
            TicketsByExpiry.Enqueue(ticket);
            OutstandingTickets[avatarId] = outstanding + 1;
            return new OASISResult<string>(value);
        }
    }

    /// <summary>Single use: a redeemed or expired ticket never works again.</summary>
    public static bool TryRedeemTicket(string ticket, out Guid avatarId, out ClaimsPrincipal session)
    {
        avatarId = Guid.Empty;
        session = null;
        if (string.IsNullOrEmpty(ticket)) return false;
        var now = DateTime.UtcNow;
        lock (TicketGate)
        {
            RemoveExpiredTickets(now);
            if (!Tickets.Remove(ticket, out var entry)) return false;
            Release(entry.AvatarId); // stays in the expiry queue until it expires; it is no longer in Tickets
            avatarId = entry.AvatarId;
            session = entry.Session;
            return true;
        }
    }

    private static void RemoveExpiredTickets(DateTime now)
    {
        while (TicketsByExpiry.Count > 0 && TicketsByExpiry.Peek().ExpiresUtc < now)
        {
            var expired = TicketsByExpiry.Dequeue();
            if (Tickets.TryGetValue(expired.Value, out var stored) && ReferenceEquals(stored, expired))
            {
                Tickets.Remove(expired.Value);
                Release(expired.AvatarId);
            }
        }
    }

    private static void Release(Guid avatarId)
    {
        if (!OutstandingTickets.TryGetValue(avatarId, out var count)) return;
        if (count <= 1) OutstandingTickets.Remove(avatarId);
        else OutstandingTickets[avatarId] = count - 1;
    }

    public static bool IsOnline(Guid avatarId) =>
        Connections.TryGetValue(avatarId, out var sockets) && sockets.Values.Any(c => c.Socket != null && c.Socket.State == WebSocketState.Open);

    /// <summary>
    /// Which of <paramref name="avatarIds"/> have a live socket on this instance, answered only for avatars that share a
    /// conversation with <paramref name="callerId"/>; everyone else reads as offline.
    /// </summary>
    public static async Task<OASISResult<Dictionary<Guid, bool>>> PresenceAsync(Guid callerId, IEnumerable<Guid> avatarIds, ConversationPartners partners)
    {
        var ids = (avatarIds ?? Enumerable.Empty<Guid>()).Distinct().ToList();
        var answer = ids.ToDictionary(id => id, _ => false);
        if (ids.Count == 0) return new OASISResult<Dictionary<Guid, bool>>(answer);
        // The partner lookup runs for every requested id, whoever is online, so the time it takes and the errors it can
        // return say nothing about whether an avatar is online.
        var shared = await partners(callerId, ids);
        if (shared == null || shared.IsError)
            return new OASISResult<Dictionary<Guid, bool>> { IsError = true, Message = $"Presence could not be checked: {shared?.Message ?? "no answer"}", Exception = shared?.Exception };
        foreach (var id in ids)
            answer[id] = shared.Result.Contains(id) && IsOnline(id);
        return new OASISResult<Dictionary<Guid, bool>>(answer);
    }

    public static async Task HandleAsync(HttpContext context)
    {
        if (!TryRedeemTicket(context.Request.Query["ticket"], out var avatarId, out var session))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        var id = Guid.NewGuid();
        var connection = new Connection();
        lock (ConnectionGate)
        {
            var sockets = Connections.GetOrAdd(avatarId, _ => new ConcurrentDictionary<Guid, Connection>());
            if (sockets.Count >= MaxSocketsPerAvatar)
            {
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                return;
            }
            sockets[id] = connection; // reserved before the upgrade so concurrent upgrades cannot pass the cap together
        }
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        Task sessionWatch = Task.CompletedTask;
        try
        {
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            connection.Socket = socket;
            sessionWatch = WatchSessionAsync(socket, session, avatarId, ended.Token);
            var buffer = new byte[MaxClientFrameBytes];
            while (socket.State == WebSocketState.Open)
            {
                var received = await socket.ReceiveAsync(buffer, ended.Token);
                if (received.MessageType == WebSocketMessageType.Close)
                {
                    if (socket.State == WebSocketState.CloseReceived)
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed by client", CancellationToken.None);
                    break;
                }
                if (!received.EndOfMessage)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Frame too large", CancellationToken.None);
                    break;
                }
                if (received.MessageType == WebSocketMessageType.Text)
                    await HandleClientFrameAsync(avatarId, connection, Encoding.UTF8.GetString(buffer, 0, received.Count));
            }
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
        finally
        {
            ended.Cancel();
            try { await sessionWatch; } catch (OperationCanceledException) { }
            lock (ConnectionGate)
            {
                if (Connections.TryGetValue(avatarId, out var sockets))
                {
                    sockets.TryRemove(id, out _);
                    if (sockets.IsEmpty) Connections.TryRemove(avatarId, out _);
                }
            }
        }
    }

    public const string TokenWithoutExpiryErrorCode = "REALTIME_TOKEN_WITHOUT_EXPIRY";

    /// <summary>The moment the principal's access token expires (its <c>exp</c> claim), or null when it carries none.</summary>
    internal static DateTime? TokenExpiryOf(ClaimsPrincipal session)
    {
        var claim = session?.FindFirst("exp")?.Value;
        return long.TryParse(claim, out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime : null;
    }

    /// <summary>How long a socket we have closed may take to answer before it is dropped.</summary>
    internal static TimeSpan CloseHandshakeWait = TimeSpan.FromSeconds(2);

    /// <summary>Clock for the token expiry; replaceable in tests.</summary>
    internal static Func<DateTime> UtcNow = () => DateTime.UtcNow;

    /// <summary>
    /// Closes the socket as soon as its session is no longer live (or cannot be confirmed), and when the access token it was opened with
    /// expires: a socket never outlives its token, so the client must fetch a new ticket (and so a token that is still valid) to stay connected.
    /// </summary>
    private static async Task WatchSessionAsync(WS socket, ClaimsPrincipal session, Guid avatarId, CancellationToken ended)
    {
        var expiresAt = TokenExpiryOf(session);
        while (!ended.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            var wait = SessionCheckInterval;
            if (expiresAt.HasValue)
            {
                var left = expiresAt.Value - UtcNow();
                if (left < wait) wait = left > TimeSpan.Zero ? left : TimeSpan.Zero;
            }
            await Task.Delay(wait, ended);
            bool live;
            if (expiresAt.HasValue && UtcNow() >= expiresAt.Value) live = false;
            else
            {
                try { live = await SessionCheck(session, avatarId, ended); }
                catch (Exception ex) when (ex is not OperationCanceledException) { live = false; }
            }
            if (live) continue;
            try { await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "The sign-in session has ended.", CancellationToken.None); }
            catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or InvalidOperationException) { }
            // The receive loop finishes the close handshake when the client answers; abort only a client that does not.
            try { await Task.Delay(CloseHandshakeWait, ended); }
            catch (OperationCanceledException) { return; }
            socket.Abort();
            return;
        }
    }

    private static async Task HandleClientFrameAsync(Guid avatarId, Connection connection, string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.GetString() != "typing")
                return;
            var now = DateTime.UtcNow;
            if (now - connection.LastTypingUtc < TypingInterval)
                return;
            connection.LastTypingUtc = now;

            var recipients = await TypingRecipientsAsync(avatarId, root);
            if (recipients == null) return;
            foreach (var recipient in recipients.Value.Recipients)
                await PublishAsync(recipient, new { type = "typing", fromAvatarId = avatarId, conversationId = recipients.Value.ConversationId });
        }
        catch (JsonException) { }
    }

    /// <summary>
    /// Who a typing frame goes to, or null when the frame names no conversation the sender belongs to: a group the sender is
    /// a member of (<c>conversationId</c>), or a direct conversation that already exists between the two (<c>toAvatarId</c>).
    /// </summary>
    private static async Task<(Guid ConversationId, List<Guid> Recipients)?> TypingRecipientsAsync(Guid avatarId, JsonElement root)
    {
        var messaging = MessagingManager.Instance;
        if (root.TryGetProperty("conversationId", out var conv) && conv.ValueKind == JsonValueKind.String &&
            Guid.TryParse(conv.GetString(), out var conversationId) && conversationId != Guid.Empty)
        {
            var group = await messaging.GetGroupAsync(avatarId, conversationId);
            if (group == null || group.IsError || group.Result == null) return null;
            return (conversationId, group.Result.ParticipantIds.Where(p => p != avatarId).ToList());
        }
        if (root.TryGetProperty("toAvatarId", out var to) && to.ValueKind == JsonValueKind.String &&
            Guid.TryParse(to.GetString(), out var toAvatar) && toAvatar != Guid.Empty && toAvatar != avatarId)
        {
            var shared = await messaging.GetConversationPartnersAmongAsync(avatarId, new[] { toAvatar });
            if (shared == null || shared.IsError || !shared.Result.Contains(toAvatar)) return null;
            return (MessagingConversation.DirectId(avatarId, toAvatar), new List<Guid> { toAvatar });
        }
        return null;
    }

    private static async Task PublishMessageAsync(Message message, IReadOnlyList<Guid> recipients)
    {
        // The sender's other devices also need the message, so it goes to them too.
        foreach (var avatarId in recipients.Append(message.FromAvatarId).Distinct())
            await PublishAsync(avatarId, new { type = "message", message });
    }

    private static Task PublishReceiptAsync(Message message, Guid byAvatarId, MessageDeliveryState state) =>
        PublishAsync(message.FromAvatarId, new
        {
            type = "receipt", messageId = message.Id, conversationId = message.EffectiveConversationId,
            state = state.ToString(), byAvatarId
        });

    /// <summary>Sends to every open socket of the avatar. Never throws: a dead socket is dropped.</summary>
    public static async Task PublishAsync(Guid avatarId, object payload)
    {
        if (!Connections.TryGetValue(avatarId, out var sockets) || sockets.IsEmpty) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        foreach (var pair in sockets.ToList())
        {
            var connection = pair.Value;
            if (connection.Socket == null) continue; // still upgrading
            if (connection.Socket.State != WebSocketState.Open)
            {
                sockets.TryRemove(pair.Key, out _);
                continue;
            }
            await connection.SendLock.WaitAsync();
            try { await connection.Socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None); }
            catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or InvalidOperationException)
            {
                sockets.TryRemove(pair.Key, out _);
            }
            finally { connection.SendLock.Release(); }
        }
    }
}
