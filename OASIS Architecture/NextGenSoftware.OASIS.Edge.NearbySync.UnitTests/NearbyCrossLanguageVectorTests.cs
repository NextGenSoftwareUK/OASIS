using System.Text;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace NextGenSoftware.OASIS.Edge.NearbySync.UnitTests;

/// <summary>
/// The envelope in Vectors/nearby-v1.json was made and signed by the OChat TypeScript port
/// (NextGenSoftwareUK/OChat, scripts/make-nearby-vector.ts). .NET must read it exactly, so OChat phones and .NET
/// Edge devices can relay and deliver each other's nearby messages.
/// </summary>
public class NearbyCrossLanguageVectorTests
{
    private static JsonElement Vector()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vectors", "nearby-v1.json")));
        return doc.RootElement.Clone();
    }

    [Fact]
    public void TypeScriptEnvelope_ParsesVerifiesAndReserialisesByteForByte()
    {
        var v = Vector();
        var bytes = Convert.FromBase64String(v.GetProperty("envelopeBase64").GetString()!);

        NearbyEnvelope.TryParse(bytes, out var envelope).Should().BeTrue();
        envelope.Id.Should().Be(Guid.Parse(v.GetProperty("id").GetString()!));
        envelope.CorrelationId.Should().Be(Guid.Parse(v.GetProperty("correlationId").GetString()!));
        envelope.Kind.Should().Be(NearbyEnvelopeKind.Request);
        envelope.SenderNodeId.Should().Be(v.GetProperty("senderNodeId").GetString());
        envelope.RecipientNodeId.Should().Be(v.GetProperty("recipientNodeId").GetString());
        envelope.HopsRemaining.Should().Be(3);
        envelope.Payload.Should().Equal(Convert.FromBase64String(v.GetProperty("payloadBase64").GetString()!));
        envelope.ToBytes().Should().Equal(bytes);

        using var receiver = new NearbyIdentity();
        var avatar = Guid.Parse(v.GetProperty("senderAvatarId").GetString()!);
        var nodeId = receiver.TrustPeer(Convert.FromBase64String(v.GetProperty("senderPublicKeySpki").GetString()!), avatar);
        nodeId.Should().Be(envelope.SenderNodeId);
        receiver.TryVerify(envelope.SenderNodeId, envelope.GetSignedBytes(), envelope.Signature, out var verifiedAvatar).Should().BeTrue();
        verifiedAvatar.Should().Be(avatar);
    }

    [Fact]
    public void TypeScriptMessagingPacket_UsesTheEdgeMessagingChannelAndFieldNames()
    {
        var v = Vector();
        var payload = Convert.FromBase64String(v.GetProperty("payloadBase64").GetString()!);
        payload[0].Should().Be(NearbyChannels.Messaging);
        using var packet = JsonDocument.Parse(Encoding.UTF8.GetString(payload, 1, payload.Length - 1));
        var message = packet.RootElement.GetProperty("Message");
        message.GetProperty("Content").GetString().Should().Be("hello from the TypeScript port");
        message.GetProperty("FromAvatarId").GetGuid().Should().Be(Guid.Parse(v.GetProperty("senderAvatarId").GetString()!));
        message.GetProperty("Id").GetGuid().Should().NotBeEmpty();
    }
}
