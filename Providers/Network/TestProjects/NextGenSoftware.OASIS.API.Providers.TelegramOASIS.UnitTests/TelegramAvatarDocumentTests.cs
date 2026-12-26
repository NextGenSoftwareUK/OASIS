using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Providers.TelegramOASIS;

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS.UnitTests;

/// <summary>The document the Telegram provider saves for an avatar holds its storage record and no credential.</summary>
[TestClass]
public sealed class TelegramAvatarDocumentTests
{
    [TestMethod]
    public void TheAvatarDocumentHoldsTheProfileAndNoCredential()
    {
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Username = "telegramuser", Email = "telegram@example.invalid",
            Password = "$2a$11$stored-password-hash", VerificationToken = "verification-token-value", ResetToken = "reset-token-value",
            JwtToken = "jwt-token-value", RefreshToken = "refresh-token-value",
            RefreshTokens = new List<RefreshToken> { new() { Token = "stored-refresh-token-value" } },
            ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [ProviderType.EthereumOASIS] = new() { new ProviderWallet { WalletAddress = "0xabc", PrivateKey = "wallet-private-key-value" } }
            }
        };

        var document = TelegramOASISProvider.AvatarToBson(avatar).ToString();

        foreach (var secret in new[] { "stored-password-hash", "verification-token-value", "reset-token-value", "jwt-token-value",
                     "refresh-token-value", "stored-refresh-token-value", "wallet-private-key-value" })
            Assert.IsFalse(document.Contains(secret), $"the stored document must not hold {secret}");
        StringAssert.Contains(document, "telegramuser");
        StringAssert.Contains(document, avatar.Id.ToString());
    }
}
