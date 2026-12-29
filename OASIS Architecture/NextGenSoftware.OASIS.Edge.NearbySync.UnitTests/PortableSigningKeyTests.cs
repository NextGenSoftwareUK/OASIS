using System.Security.Cryptography;
using NextGenSoftware.OASIS.Edge.NearbySync;
using Xunit;

public sealed class PortableSigningKeyTests
{
    [Fact]
    public void UnityAndDesktopExchangeSignedMessagesAndRestoreEachOthersKeys()
    {
        using var portable = PortableSigningKey.Private(null);
        using var desktop = new NearbyIdentity();
        var avatar = Guid.NewGuid();
        var id = desktop.TrustPeer(portable.ExportSubjectPublicKeyInfo(), avatar);
        var data = new byte[] { 30, 1 };
        Assert.True(desktop.TryVerify(id, data, portable.SignData(data, HashAlgorithmName.SHA256), out var actual));
        Assert.Equal(avatar, actual);
        using var peer = PortableSigningKey.Public(desktop.PublicKey);
        Assert.True(peer.VerifyData(data, desktop.Sign(data), HashAlgorithmName.SHA256));
        using var restoredPortable = PortableSigningKey.Private(desktop.ExportPrivateKey());
        Assert.Equal(desktop.PublicKey, restoredPortable.ExportSubjectPublicKeyInfo());
        using var restoredDesktop = new NearbyIdentity(portable.ExportPkcs8PrivateKey());
        Assert.Equal(id, restoredDesktop.NodeId);
    }
}
