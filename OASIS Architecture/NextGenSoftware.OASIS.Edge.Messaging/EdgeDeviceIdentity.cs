using System;
using System.Security.Cryptography;

namespace NextGenSoftware.OASIS.Edge.Messaging;

/// <summary>This device's key pair. <see cref="D"/> is private: store it only in the platform's protected storage.</summary>
public sealed class EdgeDeviceIdentity
{
    public Guid DeviceId { get; set; }
    public string PublicKey { get; set; } = string.Empty;
    public byte[] D { get; set; } = Array.Empty<byte>();
    public byte[] X { get; set; } = Array.Empty<byte>();
    public byte[] Y { get; set; } = Array.Empty<byte>();

    public static EdgeDeviceIdentity Create(Guid deviceId)
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var parameters = ecdh.ExportParameters(true);
        return new EdgeDeviceIdentity
        {
            DeviceId = deviceId, PublicKey = Convert.ToBase64String(ecdh.ExportSubjectPublicKeyInfo()),
            D = parameters.D!, X = parameters.Q.X!, Y = parameters.Q.Y!
        };
    }

    internal ECDiffieHellman OpenPrivateKey()
    {
        var ecdh = ECDiffieHellman.Create();
        ecdh.ImportParameters(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = D, Q = new ECPoint { X = X, Y = Y } });
        return ecdh;
    }
}
