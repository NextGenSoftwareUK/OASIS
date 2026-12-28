using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.NostrOASIS;

internal static class NostrPublicRelayRead
{
    internal static async Task<IReadOnlyList<string>> ReadAsync(Uri relay, IReadOnlyList<string> ids, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
        handler.UseCookies = false;
        using var invoker = new HttpMessageInvoker(handler, true);
        using var socket = await ConnectWithBackoffAsync(invoker, relay, deadline.Token);
        try { return await ReadConnectedAsync(socket, ids, "cosmic-" + Guid.NewGuid().ToString("N"), deadline.Token); }
        catch (Exception error)
        {
            error.Data["COSMIC.NativeStage"] = "subscription";
            throw;
        }
    }

    // Busy relays can answer the WebSocket upgrade with HTTP 503.
    internal static async Task<ClientWebSocket> ConnectWithBackoffAsync(HttpMessageInvoker invoker, Uri relay, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            var socket = new ClientWebSocket();
            try
            {
                await ConnectAsync(socket, invoker, relay, token);
                return socket;
            }
            catch (HttpRequestException error) when (error.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable && attempt < 2)
            {
                socket.Dispose();
                var delay = TimeSpan.FromSeconds(attempt + 1);
                var endpoint = relay.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
                LoggingManager.Log($"Nostr relay {endpoint} returned HTTP 503. Retrying handshake attempt {attempt + 2} of 3 in {delay.TotalMilliseconds:0} ms.", LogType.Warning);
                await Task.Delay(delay, token);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    }

    internal static async Task ConnectAsync(ClientWebSocket socket, HttpMessageInvoker invoker, Uri relay, CancellationToken token)
    {
        socket.Options.CollectHttpResponseDetails = true;
        try { await socket.ConnectAsync(relay, invoker, token); }
        catch (OperationCanceledException error)
        {
            error.Data["COSMIC.NativeStage"] = "connect";
            throw;
        }
        catch (Exception cause) when (cause is WebSocketException or HttpRequestException)
        {
            // Preserve the real cause and typed HTTP status. Never parse or log
            // credential-bearing exception messages or response headers.
            System.Net.HttpStatusCode? status = (int)socket.HttpStatusCode is >= 100 and <= 599 ? socket.HttpStatusCode : null;
            var error = new HttpRequestException("Native WebSocket handshake failed.", cause, status);
            error.Data["COSMIC.NativeStage"] = "connect";
            throw error;
        }
    }

    internal static async Task<IReadOnlyList<string>> ReadConnectedAsync(WebSocket socket, IReadOnlyList<string> ids,
        string subscription, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string request = JsonSerializer.Serialize(new object[] { "REQ", subscription,
            new { ids, kinds = new[] { 1 }, limit = ids.Count } });
        await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(request)), WebSocketMessageType.Text, true, token);
        var events = new List<string>();
        var buffer = new byte[8192];
        int frames = 0, total = 0;
        while (frames < 64)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult received;
            do
            {
                if (++frames > 64) throw new InvalidDataException("Relay frame budget exceeded.");
                received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                if (received.MessageType != WebSocketMessageType.Text)
                    throw new InvalidDataException("Relay closed or returned a non-text message before EOSE.");
                total += received.Count;
                if (total > 262144 || message.Length + received.Count > 65536)
                    throw new InvalidDataException("Relay response budget exceeded.");
                message.Write(buffer, 0, received.Count);
            } while (!received.EndOfMessage);
            string text = new UTF8Encoding(false, true).GetString(message.ToArray());
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 24 });
            var frame = document.RootElement;
            if (frame.ValueKind != JsonValueKind.Array || frame.GetArrayLength() < 2 ||
                frame[0].ValueKind != JsonValueKind.String || frame[1].ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Unexpected relay subscription/envelope; no partial selection.");
            // NIP-42: a relay may offer an authentication challenge at any time. It belongs to no subscription and needs
            // no answer for public reads; a relay that requires authentication closes the request, which is refused below.
            if (frame[0].GetString() == "AUTH" && frame.GetArrayLength() == 2) continue;
            if (frame[1].GetString() != subscription)
                throw new InvalidDataException("Unexpected relay subscription/envelope; no partial selection.");
            if (frame[0].GetString() == "EVENT" && frame.GetArrayLength() == 3)
            {
                if (events.Count == 8) throw new InvalidDataException("Relay event budget exceeded.");
                events.Add(frame[2].GetRawText());
            }
            else if (frame[0].GetString() == "EOSE" && frame.GetArrayLength() == 2)
            {
                token.ThrowIfCancellationRequested();
                return events.AsReadOnly();
            }
            else throw new InvalidDataException("Relay notice/auth/closed/unexpected message; no partial selection.");
        }
        throw new InvalidDataException("EOSE missing within relay frame budget.");
    }
}
