using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS.UnitTests;

/// <summary>
/// Saving an avatar through Pinata pins it to IPFS, which is public and permanent: the upload holds the avatar's storage record
/// and none of its credentials. The Pinata API is a local recorder on 127.0.0.1.
/// </summary>
[TestClass]
public sealed class PinataAvatarUploadTests
{
    private static readonly string[] Secrets =
    {
        "stored-password-hash", "verification-token-value", "reset-token-value", "jwt-token-value", "refresh-token-value",
        "stored-refresh-token-value", "wallet-private-key-value", "wallet-recovery-phrase-value"
    };

    private static Avatar NewAvatar() => new()
    {
        Id = Guid.NewGuid(), Username = "storeduser", Email = "stored@example.invalid",
        Password = "$2a$11$stored-password-hash", VerificationToken = "verification-token-value", ResetToken = "reset-token-value",
        JwtToken = "jwt-token-value", RefreshToken = "refresh-token-value",
        RefreshTokens = new List<RefreshToken> { new() { Token = "stored-refresh-token-value" } },
        ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>
        {
            [ProviderType.EthereumOASIS] = new() { new ProviderWallet { WalletAddress = "0xabc", PrivateKey = "wallet-private-key-value", SecretRecoveryPhrase = "wallet-recovery-phrase-value" } }
        }
    };

    [TestMethod]
    public async Task ThePinnedRecordHoldsTheProfileAndNoCredential()
    {
        using var api = new LocalHttpRecorder(request => request.Target.EndsWith("/pinning/pinJSONToIPFS")
            ? (200, "{\"IpfsHash\":\"bafyprobe\",\"PinSize\":1,\"Timestamp\":\"2026-01-01T00:00:00Z\"}")
            : (200, "{\"message\":\"ok\"}"));
        var provider = new PinataOASIS(api.Url, "key", "secret", "jwt", api.Url);
        var avatar = NewAvatar();

        var result = await provider.SaveAvatarAsync(avatar);

        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual("bafyprobe", avatar.ProviderUniqueStorageKey[ProviderType.PinataOASIS]);
        var upload = api.Requests.Single(r => r.Target.EndsWith("/pinning/pinJSONToIPFS")).Body;
        foreach (var secret in Secrets)
            Assert.IsFalse(upload.Contains(secret), $"the pinned record must not hold {secret}");
        StringAssert.Contains(upload, "storeduser");
        StringAssert.Contains(upload, avatar.Id.ToString());
        Assert.AreEqual("wallet-private-key-value", avatar.ProviderWallets[ProviderType.EthereumOASIS][0].PrivateKey, "the caller's avatar must not change");
    }
}
