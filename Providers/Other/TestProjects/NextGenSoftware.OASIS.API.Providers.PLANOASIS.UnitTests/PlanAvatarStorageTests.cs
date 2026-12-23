using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Xunit;
using Provider = global::NextGenSoftware.OASIS.API.Providers.BlockStackOASIS.PLANOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PLANOASIS.UnitTests;

/// <summary>
/// The PLAN service is outside the OASIS databases: saving an avatar sends it the avatar's storage record and none of its
/// credentials. The PLAN API is a local recorder on 127.0.0.1.
/// </summary>
public sealed class PlanAvatarStorageTests
{
    [Fact]
    public async Task TheSavedAvatarSentToPlanHoldsTheProfileAndNoCredential()
    {
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Username = "planuser", Email = "plan@example.invalid",
            Password = "$2a$11$stored-password-hash", VerificationToken = "verification-token-value", ResetToken = "reset-token-value",
            JwtToken = "jwt-token-value", RefreshToken = "refresh-token-value",
            RefreshTokens = new List<RefreshToken> { new() { Token = "stored-refresh-token-value" } },
            ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [ProviderType.EthereumOASIS] = new() { new ProviderWallet { WalletAddress = "0xabc", PrivateKey = "wallet-private-key-value" } }
            }
        };
        using var api = new LocalHttpRecorder(request => (200, request.Body));
        var provider = new Provider(api.Url);

        var result = await provider.SaveAvatarAsync(avatar);

        var sent = Assert.Single(api.Requests);
        Assert.Equal("PUT", sent.Method);
        Assert.Equal($"/avatars/{avatar.Id}", sent.Target);
        foreach (var secret in new[] { "stored-password-hash", "verification-token-value", "reset-token-value", "jwt-token-value",
                     "refresh-token-value", "stored-refresh-token-value", "wallet-private-key-value" })
            Assert.DoesNotContain(secret, sent.Body);
        Assert.Contains("planuser", sent.Body);
        Assert.False(result.IsError, result.Message);
        Assert.Equal("planuser", result.Result.Username);
    }
}
