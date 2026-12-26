using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core;

namespace NextGenSoftware.OASIS.API.Providers.WorldIDOASIS.UnitTests;

/// <summary>
/// World ID stores no avatars, so its loaders report not found rather than inventing an avatar for any name. A proof is
/// verified only against the action configured for the app and the authenticated caller's avatar id. The World ID API is an
/// in-process handler; nothing is sent to Worldcoin.
/// </summary>
[TestClass][DoNotParallelize]
public sealed class WorldIdAvatarAndProofTests
{
    [TestMethod]
    public async Task LoadingAnAvatarByAnyUsernameReportsNotFound()
    {
        var provider = new WorldIDOASIS("app_test", "key", "configured-action", new RecordingHandler());

        var result = await provider.LoadAvatarByUsernameAsync("nobody");

        Assert.IsTrue(result.IsError, "World ID must not return an avatar for a name it never verified.");
        Assert.IsNull(result.Result);
        Assert.IsTrue(provider.LoadAvatarByProviderKey("0x1234").IsError);
    }

    [TestMethod]
    public async Task AProofIsVerifiedForTheConfiguredActionAndTheCallersAvatar()
    {
        var http = new RecordingHandler();
        var provider = new WorldIDOASIS("app_test", "key", "configured-action", http);
        var caller = Guid.NewGuid();
        var previous = OASISRequestContext.CurrentAvatarId;
        try
        {
            OASISRequestContext.CurrentAvatarId = caller;

            var result = await provider.VerifyProofAsync("0xroot", "0xnullifier", "0xproof");

            Assert.IsFalse(result.IsError, result.Message);
            using var sent = JsonDocument.Parse(http.Bodies.Single());
            Assert.AreEqual("configured-action", sent.RootElement.GetProperty("action").GetString());
            Assert.AreEqual(caller.ToString("D"), sent.RootElement.GetProperty("signal").GetString());
            Assert.AreEqual("/api/v2/verify/app_test", http.Requests.Single().AbsolutePath);
        }
        finally
        {
            OASISRequestContext.CurrentAvatarId = previous;
        }
    }

    [TestMethod]
    public async Task WithNoAuthenticatedCallerNoProofIsSent()
    {
        var http = new RecordingHandler();
        var provider = new WorldIDOASIS("app_test", "key", "configured-action", http);
        var previous = OASISRequestContext.CurrentAvatarId;
        try
        {
            OASISRequestContext.CurrentAvatarId = null;

            var result = await provider.VerifyProofAsync("0xroot", "0xnullifier", "0xproof");

            Assert.IsTrue(result.IsError);
            Assert.AreEqual(0, http.Requests.Count);
        }
        finally
        {
            OASISRequestContext.CurrentAvatarId = previous;
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();
        public List<string> Bodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            Bodies.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"success\":true}", Encoding.UTF8, "application/json") };
        }
    }
}
