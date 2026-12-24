using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.UnitTests;

/// <summary>
/// The avatar record the Arbitrum contract provider (the one registered in legacy HyperDrive mode) writes to the chain holds
/// the avatar's storage record: a chain record is public and permanent, so no credential is ever in it.
/// </summary>
[TestClass]
public sealed class ArbitrumAvatarRecordTests
{
    [TestMethod]
    public void TheChainRecordHoldsTheProfileAndNoCredential()
    {
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Username = "arbuser", Email = "arb@example.invalid",
            Password = "$2a$11$stored-password-hash", VerificationToken = "verification-token-value", ResetToken = "reset-token-value",
            JwtToken = "jwt-token-value", RefreshToken = "refresh-token-value",
            RefreshTokens = new List<RefreshToken> { new() { Token = "stored-refresh-token-value" } },
            ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [ProviderType.ArbitrumOASIS] = new() { new ProviderWallet { WalletAddress = "0xabc", PrivateKey = "wallet-private-key-value" } }
            }
        };

        var info = ArbitrumOASIS.AvatarRecordInfo(avatar);

        foreach (var secret in new[] { "stored-password-hash", "verification-token-value", "reset-token-value", "jwt-token-value",
                     "refresh-token-value", "stored-refresh-token-value", "wallet-private-key-value" })
            Assert.IsFalse(info.Contains(secret), $"the chain record must not hold {secret}");
        StringAssert.Contains(info, "arbuser");
    }
}
