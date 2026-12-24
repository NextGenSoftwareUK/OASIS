using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.UnitTests;

/// <summary>
/// The avatar row EOSIO (and Telos and SEEDS, which save through it) writes to the chain table holds the avatar's storage
/// record: a chain table is public and permanent, so no password hash, token or wallet key is ever in it.
/// </summary>
[TestClass]
public sealed class EosioAvatarRowTests
{
    [TestMethod]
    public void TheAvatarRowHoldsTheProfileAndNoCredential()
    {
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Username = "rowuser", Email = "row@example.invalid",
            Password = "$2a$11$stored-password-hash", VerificationToken = "verification-token-value",
            ResetToken = "reset-token-value", JwtToken = "jwt-token-value", RefreshToken = "refresh-token-value",
            RefreshTokens = new List<RefreshToken> { new() { Token = "stored-refresh-token-value" } },
            ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [ProviderType.EOSIOOASIS] = new() { new ProviderWallet { WalletAddress = "rowuser11111", PrivateKey = "wallet-private-key-value" } }
            }
        };

        var info = EOSIOOASIS.AvatarRowInfo(avatar);

        foreach (var secret in new[] { "stored-password-hash", "verification-token-value", "reset-token-value", "jwt-token-value",
                     "refresh-token-value", "stored-refresh-token-value", "wallet-private-key-value" })
            Assert.IsFalse(info.Contains(secret), $"the chain row must not hold {secret}");
        StringAssert.Contains(info, "rowuser");
        StringAssert.Contains(info, avatar.Id.ToString());

        var read = (IAvatar)NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OasisJson.Deserialize(info, typeof(NextGenSoftware.OASIS.API.Core.Holons.Avatar));
        Assert.AreEqual(avatar.Id, read.Id);
    }
}
