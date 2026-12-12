using System.Text.Json;
using NextGenSoftware.OASIS.Edge.Messaging;
using Xunit;

namespace NextGenSoftware.OASIS.Edge.Messaging.UnitTests;

public sealed class EdgeKeyFingerprintTests
{
    [Fact]
    public void DeviceFingerprint_MatchesTheSharedVector_ComputedByTheJavaScriptEngine()
    {
        using var vector = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "e2e-v1.json")));
        var root = vector.RootElement;
        Assert.Equal(root.GetProperty("fingerprint").GetString(),
            EdgeKeyFingerprint.ForDevice(root.GetProperty("identity").GetProperty("publicKey").GetString()!));
    }

    [Fact]
    public void SafetyNumber_IsTheSameFromBothSides_AndChangesWithTheKey()
    {
        var alice = EdgeDeviceIdentity.Create(Guid.NewGuid());
        var bob = EdgeDeviceIdentity.Create(Guid.NewGuid());
        var mallory = EdgeDeviceIdentity.Create(Guid.NewGuid());

        var number = EdgeKeyFingerprint.SafetyNumber(alice.PublicKey, bob.PublicKey);

        Assert.Equal(number, EdgeKeyFingerprint.SafetyNumber(bob.PublicKey, alice.PublicKey));
        Assert.Matches(@"^(\d{5} ){11}\d{5}$", number);
        Assert.NotEqual(number, EdgeKeyFingerprint.SafetyNumber(alice.PublicKey, mallory.PublicKey));
    }
}
