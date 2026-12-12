using System.Net;
using System.Security.Cryptography;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Messaging;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class MessagingPushTests
{
    private sealed class MemoryStore : IPushSubscriptionStore
    {
        public readonly List<MessagingPushSubscription> All = new();
        public Task<OASISResult<MessagingPushSubscription>> SaveAsync(MessagingPushSubscription s)
        {
            All.RemoveAll(x => x.Id == s.Id); All.Add(s);
            return Task.FromResult(new OASISResult<MessagingPushSubscription> { Result = s });
        }
        public Task<OASISResult<List<MessagingPushSubscription>>> ListAsync(Guid avatarId) =>
            Task.FromResult(new OASISResult<List<MessagingPushSubscription>> { Result = All.Where(x => x.AvatarId == avatarId).OrderBy(x => x.CreatedAt).ToList() });
        public Task<OASISResult<bool>> DeleteAsync(Guid avatarId, Guid id)
        {
            var n = All.RemoveAll(x => x.Id == id && x.AvatarId == avatarId);
            var r = new OASISResult<bool> { Result = n > 0 };
            if (n == 0) { r.IsError = true; r.Message = "not found"; }
            return Task.FromResult(r);
        }
    }

    private sealed class FakeSender : IWebPushSender
    {
        public readonly List<(MessagingPushSubscription Sub, string Payload, int Ttl)> Sent = new();
        public Func<MessagingPushSubscription, PushDeliveryOutcome> Outcome = _ => PushDeliveryOutcome.Delivered;
        public Task<PushDeliveryOutcome> SendAsync(MessagingPushSubscription s, string payload, int ttl)
        {
            Sent.Add((s, payload, ttl));
            return Task.FromResult(Outcome(s));
        }
    }

    private static readonly Guid Alice = Guid.Parse("0a1ce000-0000-4000-8000-000000000001");
    private static readonly Guid Bob = Guid.Parse("0b0b0000-0000-4000-8000-000000000002");

    private static MessagingPushSettings Settings(bool enabled = true)
    {
        var keys = NewVapidKeys();
        return new MessagingPushSettings { Enabled = enabled, VapidSubject = "mailto:ops@example.test", VapidPublicKey = keys.PublicKey, VapidPrivateKey = keys.PrivateKey };
    }

    /// <summary>A real browser-shaped subscription: a P-256 public key (65 bytes, base64url) and a 16-byte auth secret.</summary>
    private static RegisterPushSubscriptionRequest Request(string host = "fcm.googleapis.com", string path = "/fcm/send/abc")
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdh.ExportParameters(false);
        var point = new byte[] { 4 }.Concat(p.Q.X!).Concat(p.Q.Y!).ToArray();
        return new RegisterPushSubscriptionRequest { Endpoint = $"https://{host}{path}", P256dh = UrlEncode(point), Auth = UrlEncode(RandomNumberGenerator.GetBytes(16)) };
    }


    /// <summary>A fresh VAPID key pair in the wire format (RFC 8292): base64url raw P-256 public point (65 bytes) and private scalar (32 bytes).</summary>
    private static (string PublicKey, string PrivateKey) NewVapidKeys()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(true);
        return (UrlEncode(new byte[] { 4 }.Concat(p.Q.X!).Concat(p.Q.Y!).ToArray()), UrlEncode(p.D!));
    }

    private static string UrlEncode(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static (MessagingPushService Service, MemoryStore Store, FakeSender Sender) Make(MessagingPushSettings? s = null)
    {
        var store = new MemoryStore(); var sender = new FakeSender();
        return (new MessagingPushService(s ?? Settings(), store, sender), store, sender);
    }

    [Fact]
    public async Task Register_StoresForTheCaller_AndTheSameEndpointReplacesItself()
    {
        var (svc, store, _) = Make();
        var req = Request();
        var first = await svc.RegisterAsync(Alice, req);
        var again = await svc.RegisterAsync(Alice, req);
        Assert.False(first.IsError); Assert.False(again.IsError);
        Assert.Equal(first.Result.Id, again.Result.Id);
        Assert.Single(store.All);
        Assert.Equal(Alice, store.All[0].AvatarId);
        Assert.Equal("webpush", store.All[0].Platform);
    }

    [Theory]
    [InlineData("http://fcm.googleapis.com/fcm/send/x")]
    [InlineData("https://127.0.0.1/steal")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://localhost:8080/")]
    [InlineData("https://evil.example/fcm.googleapis.com")]
    [InlineData("https://fcm.googleapis.com.evil.example/x")]
    [InlineData("https://user:pw@fcm.googleapis.com/x")]
    [InlineData("not a url")]
    [InlineData("")]
    public async Task Register_RefusesEndpointsThatAreNotAnAllowedHttpsPushService(string endpoint)
    {
        var (svc, store, _) = Make();
        var req = Request(); req.Endpoint = endpoint;
        var result = await svc.RegisterAsync(Alice, req);
        Assert.True(result.IsError);
        Assert.Empty(store.All);
    }

    [Theory]
    [InlineData("fcm.googleapis.com")]
    [InlineData("updates.push.services.mozilla.com")]
    [InlineData("web.push.apple.com")]
    [InlineData("wns2-par02p.notify.windows.com")]
    public async Task Register_AcceptsTheBrowserPushServices(string host)
    {
        var (svc, _, _) = Make();
        Assert.False((await svc.RegisterAsync(Alice, Request(host))).IsError);
    }

    [Fact]
    public async Task Register_RefusesBadKeys_UnknownPlatforms_AndMissingBody()
    {
        var (svc, _, _) = Make();
        var bad = Request(); bad.P256dh = "AAAA";
        Assert.True((await svc.RegisterAsync(Alice, bad)).IsError);
        var shortAuth = Request(); shortAuth.Auth = "AAAA";
        Assert.True((await svc.RegisterAsync(Alice, shortAuth)).IsError);
        var apns = Request(); apns.Platform = "apns";
        var r = await svc.RegisterAsync(Alice, apns);
        Assert.True(r.IsError); Assert.Contains("not supported yet", r.Message);
        Assert.True((await svc.RegisterAsync(Alice, null!)).IsError);
    }

    [Fact]
    public async Task Register_StopsAtTheLimit_ButStillRefreshesAnExistingEndpoint()
    {
        var settings = Settings(); settings.MaximumSubscriptionsPerAvatar = 2;
        var (svc, store, _) = Make(settings);
        var one = Request(path: "/1"); var two = Request(path: "/2");
        Assert.False((await svc.RegisterAsync(Alice, one)).IsError);
        Assert.False((await svc.RegisterAsync(Alice, two)).IsError);
        Assert.True((await svc.RegisterAsync(Alice, Request(path: "/3"))).IsError);
        Assert.False((await svc.RegisterAsync(Alice, one)).IsError);
        Assert.False((await svc.RegisterAsync(Bob, Request(path: "/3"))).IsError); // the limit is per avatar
        Assert.Equal(3, store.All.Count);
    }

    [Fact]
    public async Task Disabled_RefusesRegistration_AndHidesTheKey()
    {
        var (svc, store, _) = Make(Settings(enabled: false));
        Assert.True((await svc.RegisterAsync(Alice, Request())).IsError);
        Assert.Empty(store.All);
        var key = svc.GetVapidKey().Result;
        Assert.False(key.Enabled); Assert.Null(key.PublicKey);
    }

    [Fact]
    public void Enabled_NeedsBothKeys_AndNeverExposesThePrivateOne()
    {
        var s = Settings(); s.VapidPrivateKey = "";
        Assert.False(Make(s).Service.Enabled);
        var ok = Make();
        var key = ok.Service.GetVapidKey().Result;
        Assert.True(key.Enabled);
        Assert.Equal(Settings().VapidPublicKey.Length, key.PublicKey.Length);
        Assert.DoesNotContain("Private", System.Text.Json.JsonSerializer.Serialize(key));
    }

    [Fact]
    public async Task Notify_PushesToTheRecipientsDevicesOnly_WithNoMessageText()
    {
        var (svc, _, sender) = Make();
        await svc.RegisterAsync(Bob, Request(path: "/phone"));
        await svc.RegisterAsync(Bob, Request(path: "/laptop"));
        await svc.RegisterAsync(Alice, Request(path: "/alice"));
        var conversation = Guid.NewGuid();
        var message = new Message { Id = Guid.NewGuid(), FromAvatarId = Alice, ToAvatarId = Bob, ConversationId = conversation, Content = "oasis-e2e:v1:SECRET-CIPHERTEXT" };

        await svc.NotifyAsync(message, new[] { Bob, Alice, Bob });

        Assert.Equal(2, sender.Sent.Count);
        Assert.All(sender.Sent, s => Assert.Equal(Bob, s.Sub.AvatarId));
        Assert.All(sender.Sent, s => Assert.Equal(86400, s.Ttl));
        var payload = sender.Sent[0].Payload;
        Assert.DoesNotContain("SECRET", payload); Assert.DoesNotContain("oasis-e2e", payload);
        using var json = System.Text.Json.JsonDocument.Parse(payload);
        Assert.Equal("message", json.RootElement.GetProperty("type").GetString());
        Assert.Equal(conversation, json.RootElement.GetProperty("conversationId").GetGuid());
        Assert.Equal(Alice, json.RootElement.GetProperty("fromAvatarId").GetGuid());
    }

    [Fact]
    public async Task Notify_RemovesSubscriptionsThePushServiceSaysAreGone_AndKeepsFailedOnes()
    {
        var (svc, store, sender) = Make();
        await svc.RegisterAsync(Bob, Request(path: "/gone"));
        await svc.RegisterAsync(Bob, Request(path: "/flaky"));
        await svc.RegisterAsync(Bob, Request(path: "/fine"));
        sender.Outcome = s => s.Endpoint.EndsWith("/gone") ? PushDeliveryOutcome.Gone : s.Endpoint.EndsWith("/flaky") ? PushDeliveryOutcome.Failed : PushDeliveryOutcome.Delivered;

        await svc.NotifyAsync(new Message { FromAvatarId = Alice, ConversationId = Guid.NewGuid() }, new[] { Bob });

        Assert.Equal(2, store.All.Count);
        Assert.DoesNotContain(store.All, x => x.Endpoint.EndsWith("/gone"));
        Assert.Contains(store.All, x => x.Endpoint.EndsWith("/flaky"));
    }

    [Fact]
    public async Task Notify_NeverThrows_WhenTheSenderOrTheStoreFails_AndStillReachesOthers()
    {
        var (svc, _, sender) = Make();
        await svc.RegisterAsync(Bob, Request(path: "/one"));
        await svc.RegisterAsync(Bob, Request(path: "/two"));
        var calls = 0;
        sender.Outcome = _ => { calls++; if (calls == 1) throw new InvalidOperationException("boom"); return PushDeliveryOutcome.Delivered; };
        await svc.NotifyAsync(new Message { FromAvatarId = Alice, ConversationId = Guid.NewGuid() }, new[] { Bob });
        Assert.Equal(2, sender.Sent.Count);
    }

    [Fact]
    public async Task Notify_DoesNothingWhenDisabled()
    {
        var (svc, store, sender) = Make(Settings(enabled: false));
        store.All.Add(new MessagingPushSubscription { Id = Guid.NewGuid(), AvatarId = Bob, Endpoint = "https://fcm.googleapis.com/x" });
        await svc.NotifyAsync(new Message { FromAvatarId = Alice }, new[] { Bob });
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task OnlyTheOwnerCanDeleteASubscription()
    {
        var (svc, store, _) = Make();
        var sub = (await svc.RegisterAsync(Bob, Request())).Result;
        Assert.True((await svc.DeleteAsync(Alice, sub.Id)).IsError);
        Assert.Single(store.All);
        Assert.False((await svc.DeleteAsync(Bob, sub.Id)).IsError);
        Assert.Empty(store.All);
    }

    // ---- the real sender, against a stub push service ----

    private sealed class StubPushService : HttpMessageHandler
    {
        public HttpStatusCode Status = HttpStatusCode.Created;
        public HttpRequestMessage? Request; public byte[]? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request; Body = request.Content == null ? null : await request.Content.ReadAsByteArrayAsync(ct);
            return new HttpResponseMessage(Status);
        }
    }

    [Fact]
    public async Task Sender_SendsAnEncryptedVapidSignedPush_AndMapsTheStatuses()
    {
        var settings = Settings();
        var stub = new StubPushService();
        using var sender = new WebPushLibrarySender(settings, new HttpClient(stub));
        var req = Request();
        var sub = new MessagingPushSubscription { Id = Guid.NewGuid(), AvatarId = Bob, Endpoint = req.Endpoint, P256dh = req.P256dh, Auth = req.Auth };
        var text = "{\"type\":\"message\",\"conversationId\":\"PLAINTEXT-MARKER\"}";

        Assert.Equal(PushDeliveryOutcome.Delivered, await sender.SendAsync(sub, text, 600));

        Assert.Equal(HttpMethod.Post, stub.Request!.Method);
        Assert.Equal(req.Endpoint, stub.Request.RequestUri!.ToString());
        Assert.Equal("600", stub.Request.Headers.GetValues("TTL").Single());
        var auth = stub.Request.Headers.Authorization!;
        Assert.Equal("vapid", auth.Scheme);                                  // RFC 8292, which Apple's push service requires
        Assert.Contains("k=" + settings.VapidPublicKey, auth.Parameter);
        Assert.Contains("t=", auth.Parameter);
        Assert.Contains("aes128gcm", stub.Request.Content!.Headers.ContentEncoding);
        Assert.DoesNotContain("PLAINTEXT-MARKER", System.Text.Encoding.UTF8.GetString(stub.Body!)); // the push service sees ciphertext only

        stub.Status = HttpStatusCode.Gone;
        Assert.Equal(PushDeliveryOutcome.Gone, await sender.SendAsync(sub, text, 60));
        stub.Status = HttpStatusCode.NotFound;
        Assert.Equal(PushDeliveryOutcome.Gone, await sender.SendAsync(sub, text, 60));
        stub.Status = HttpStatusCode.InternalServerError;
        Assert.Equal(PushDeliveryOutcome.Failed, await sender.SendAsync(sub, text, 60));
    }
}
