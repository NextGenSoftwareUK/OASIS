using System;

namespace NextGenSoftware.OASIS.Edge.Messaging;

/// <summary>A device's public key: ECDH P-256 SubjectPublicKeyInfo, base64.</summary>
public sealed class EdgeDevicePublicKey
{
    public Guid DeviceId { get; set; }
    public string PublicKey { get; set; } = string.Empty;
}
