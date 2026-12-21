using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

public class SandboxStripeEventTests
{
    [Theory]
    [InlineData(true, false, "cs_test_123")]
    [InlineData(false, true, "cs_test_123")]
    [InlineData(false, false, "cs_live_123")]
    [InlineData(false, false, "cs_test_123/other")]
    public async Task RejectsWrongScopeOrIdentityBeforeReadingStripe(bool live, bool resourceLive, string id)
    {
        const string secret = "whsec_fixture";
        long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string body = System.Text.Json.JsonSerializer.Serialize(new {
            id = "evt_123", @object = "event", type = "checkout.session.completed",
            created = timestamp, api_version = "2026-04-22.dahlia", livemode = live,
            data = new { @object = new { id, @object = "checkout.session", livemode = resourceLive } }
        });
        var digest = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));
        string signature = $"t={timestamp},v1={Convert.ToHexString(digest).ToLowerInvariant()}";
        var client = new Mock<Stripe.IStripeClient>(MockBehavior.Strict);
        await Assert.ThrowsAsync<ArgumentException>(() => SandboxStripeEvent.ReadAsync(
            body, signature, secret, client.Object, CancellationToken.None));
        await Assert.ThrowsAsync<Stripe.StripeException>(() => SandboxStripeEvent.ReadAsync(
            body + " ", signature, secret, client.Object, CancellationToken.None));
        client.VerifyNoOtherCalls();
    }
}
