using System.Security.Cryptography;
using System.Text.Json;
using NextGenSoftware.OASIS.Edge.Messaging;
using Xunit;

namespace NextGenSoftware.OASIS.Edge.Messaging.UnitTests;

public sealed class EdgeMessageCryptoTests
{
    [Fact]
    public void Decrypts_TheVectorProducedByTheJavaScriptEngine()
    {
        using var vector = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "e2e-v1.json")));
        var root = vector.RootElement;
        var identity = root.GetProperty("identity");
        var jwk = identity.GetProperty("privateKey");
        var device = new EdgeDeviceIdentity
        {
            DeviceId = identity.GetProperty("deviceId").GetGuid(), PublicKey = identity.GetProperty("publicKey").GetString()!,
            D = Url(jwk.GetProperty("d").GetString()!), X = Url(jwk.GetProperty("x").GetString()!), Y = Url(jwk.GetProperty("y").GetString()!)
        };
        var context = root.GetProperty("context");

        var plain = EdgeMessageCrypto.Decrypt(root.GetProperty("sealed").GetString()!,
            context.GetProperty("messageId").GetGuid(), context.GetProperty("fromAvatarId").GetGuid(), device);

        Assert.Equal(root.GetProperty("plain").GetString(), plain);
    }

    [Fact]
    public void RoundTrips_AndRefusesOtherDevicesOrRelabelledMessages()
    {
        var bob = EdgeDeviceIdentity.Create(Guid.NewGuid());
        var eve = EdgeDeviceIdentity.Create(Guid.NewGuid());
        var message = Guid.NewGuid();
        var alice = Guid.NewGuid();
        var sealedContent = EdgeMessageCrypto.Encrypt("héllo", message, alice, Guid.NewGuid(),
            new[] { new EdgeDevicePublicKey { DeviceId = bob.DeviceId, PublicKey = bob.PublicKey } });

        Assert.DoesNotContain("héllo", sealedContent);
        Assert.Equal("héllo", EdgeMessageCrypto.Decrypt(sealedContent, message, alice, bob));
        Assert.ThrowsAny<CryptographicException>(() => EdgeMessageCrypto.Decrypt(sealedContent, message, alice, eve));
        Assert.ThrowsAny<CryptographicException>(() => EdgeMessageCrypto.Decrypt(sealedContent, message, Guid.NewGuid(), bob));
    }

    private static byte[] Url(string value) => Convert.FromBase64String(
        value.Replace('-', '+').Replace('_', '/').PadRight(value.Length + (4 - value.Length % 4) % 4, '='));
}
