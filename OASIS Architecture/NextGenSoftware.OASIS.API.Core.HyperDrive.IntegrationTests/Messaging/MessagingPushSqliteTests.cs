using Xunit;
using System.Security.Cryptography;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Messaging;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>The push service over the real messaging manager and a real SQLite store (no Atlas): a stored message pushes to the recipient's registered devices, with no message text.</summary>
[Collection(MessagingStoreCollection.Name)]
public sealed class MessagingPushSqliteTests
{
    private sealed class RecordingSender : IWebPushSender
    {
        public readonly List<(MessagingPushSubscription Sub, string Payload)> Sent = new();
        public Func<MessagingPushSubscription, PushDeliveryOutcome> Outcome = _ => PushDeliveryOutcome.Delivered;
        public Task<PushDeliveryOutcome> SendAsync(MessagingPushSubscription s, string payload, int ttl) { lock (Sent) Sent.Add((s, payload)); return Task.FromResult(Outcome(s)); }
    }

    private readonly MessagingStoreFixture _fx;
    private readonly Guid _alice = Guid.NewGuid(), _bob = Guid.NewGuid();
    public MessagingPushSqliteTests(MessagingStoreFixture fx) => _fx = fx;


    /// <summary>A fresh VAPID key pair in the wire format (RFC 8292): base64url raw P-256 public point (65 bytes) and private scalar (32 bytes).</summary>
    private static (string PublicKey, string PrivateKey) NewVapidKeys()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(true);
        return (UrlEncode(new byte[] { 4 }.Concat(p.Q.X!).Concat(p.Q.Y!).ToArray()), UrlEncode(p.D!));
    }

    private static string UrlEncode(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static RegisterPushSubscriptionRequest Request(string path)
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdh.ExportParameters(false);
        return new RegisterPushSubscriptionRequest
        {
            Endpoint = "https://fcm.googleapis.com/fcm/send/" + path,
            P256dh = UrlEncode(new byte[] { 4 }.Concat(p.Q.X!).Concat(p.Q.Y!).ToArray()),
            Auth = UrlEncode(RandomNumberGenerator.GetBytes(16))
        };
    }

    private (MessagingPushService Service, RecordingSender Sender) Service()
    {
        var keys = NewVapidKeys();
        var settings = new MessagingPushSettings { Enabled = true, VapidSubject = "mailto:ops@example.test", VapidPublicKey = keys.PublicKey, VapidPrivateKey = keys.PrivateKey };
        var sender = new RecordingSender();
        return (new MessagingPushService(settings, new HolonPushSubscriptionStore(() => _fx.Holons), sender), sender);
    }

    private async Task WaitFor(Func<bool> done)
    {
        var end = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < end) await Task.Delay(25);
        Assert.True(done(), "timed out");
    }

    [Fact]
    public async Task Subscriptions_PersistPerAvatar_ReplaceByEndpoint_AndOnlyTheOwnerCanDelete()
    {
        var (svc, _) = Service();
        var device = Guid.NewGuid();
        var first = await svc.RegisterAsync(_bob, Request("phone"));
        Assert.False(first.IsError, first.Message);
        var again = await svc.RegisterAsync(_bob, new RegisterPushSubscriptionRequest { Endpoint = first.Result.Endpoint, P256dh = first.Result.P256dh, Auth = first.Result.Auth, DeviceId = device });
        Assert.Equal(first.Result.Id, again.Result.Id);
        Assert.False((await svc.RegisterAsync(_bob, Request("laptop"))).IsError);

        var mine = await svc.ListAsync(_bob);
        Assert.Equal(2, mine.Result.Count);
        Assert.Equal(device, mine.Result.Single(s => s.Id == first.Result.Id).DeviceId);
        Assert.Empty((await svc.ListAsync(_alice)).Result);

        Assert.True((await svc.DeleteAsync(_alice, first.Result.Id)).IsError);
        Assert.Equal(2, (await svc.ListAsync(_bob)).Result.Count);
        Assert.False((await svc.DeleteAsync(_bob, first.Result.Id)).IsError);
        Assert.Single((await svc.ListAsync(_bob)).Result);
    }

    [Fact]
    public async Task AStoredMessage_PushesToTheRecipientsDevices_WithoutItsText_AndDeadEndpointsAreRemoved()
    {
        var (svc, sender) = Service();
        await svc.RegisterAsync(_bob, Request("alive"));
        await svc.RegisterAsync(_bob, Request("dead"));
        sender.Outcome = s => s.Endpoint.EndsWith("/dead") ? PushDeliveryOutcome.Gone : PushDeliveryOutcome.Delivered;
        _fx.Messaging.MessageStored += (message, recipients) => _ = svc.NotifyAsync(message, recipients);

        const string secret = "oasis-e2e:v1:CIPHERTEXT-THE-SERVER-STORES";
        var sent = await _fx.Messaging.SendMessageToAvatarAsync(_alice, _bob, secret);
        Assert.False(sent.IsError, sent.Message);
        var conversation = MessagingConversation.DirectId(_alice, _bob);

        await WaitFor(() => { lock (sender.Sent) return sender.Sent.Count >= 2; });
        lock (sender.Sent)
        {
            Assert.All(sender.Sent, s => Assert.Equal(_bob, s.Sub.AvatarId));
            Assert.All(sender.Sent, s => Assert.DoesNotContain("CIPHERTEXT", s.Payload));
            Assert.All(sender.Sent, s => Assert.Contains(conversation.ToString(), s.Payload));
        }
        await WaitFor(() => svc.ListAsync(_bob).Result.Result.Count == 1);
        Assert.EndsWith("/alive", (await svc.ListAsync(_bob)).Result.Single().Endpoint);
    }
}
