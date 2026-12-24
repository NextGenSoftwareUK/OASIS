using Aptos;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS.UnitTests;

/// <summary>
/// Saving an avatar on Aptos writes it to a public, permanent ledger: the record holds the avatar's storage record and none of its
/// credentials. The node is the loopback stub.
/// </summary>
[TestClass]
public sealed class AptosAvatarStorageTests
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
    public async Task TheOnChainRecordHoldsTheProfileAndNoCredential()
    {
        using var node = new AptosFullnodeStub(serveTransactions: true);
        var key = new Ed25519PrivateKey("0x" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(), strict: false);
        using var provider = new AptosOASIS(node.Url, "local", key.ToString(), new Ed25519Account(key).Address.ToString());
        var avatar = NewAvatar();

        var saved = await provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(saved.IsError, saved.Message);
        AssertStoredRecordIsClean(node, avatar);

        var loaded = await provider.LoadAvatarAsync(avatar.Id);
        Assert.IsFalse(loaded.IsError, loaded.Message + " " + loaded.Exception);
        Assert.AreEqual("storeduser", loaded.Result.Username);

        var deleted = await provider.DeleteAvatarAsync(avatar.Id, softDelete: true);
        Assert.IsFalse(deleted.IsError, deleted.Message);
        AssertStoredRecordIsClean(node, avatar);
        Assert.AreEqual("wallet-private-key-value", avatar.ProviderWallets[ProviderType.EthereumOASIS][0].PrivateKey, "the caller's avatar must not change");
    }

    private static void AssertStoredRecordIsClean(AptosFullnodeStub node, IAvatar avatar)
    {
        Assert.IsNotNull(node.Record);
        foreach (var secret in Secrets)
            Assert.IsFalse(node.Record.Contains(secret), $"the on-chain record must not hold {secret}");
        StringAssert.Contains(node.Record, "storeduser");
        StringAssert.Contains(node.Record, avatar.Id.ToString());
    }
}
