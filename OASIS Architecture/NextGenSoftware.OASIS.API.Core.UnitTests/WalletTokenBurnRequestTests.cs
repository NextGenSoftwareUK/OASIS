using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class WalletTokenBurnRequestTests
{
    [Fact]
    public void BurnProjectionPreservesAmountAvatarAndAssetAndSignsWithTheBurnWallet()
    {
        var request = new BurnWeb4TokenRequest
        {
            Amount = 0.123m, BurntByAvatarId = Guid.NewGuid(), Web3TokenId = Guid.NewGuid(),
            TokenAddress = "0.0.1001", OwnerPrivateKey = "caller-private-key",
            OwnerPublicKey = "caller-public-key", OwnerSeedPhrase = "caller-seed"
        };
        var burnWallet = new NextGenSoftware.OASIS.API.Core.Objects.ProviderWallet
            { PrivateKey = "proven-private-key", PublicKey = "proven-public-key", WalletAddress = "proven-address" };
        var projected = WalletManager.CreateProviderTokenBurnRequest(request, burnWallet);
        Assert.Equal(request.Amount, projected.Amount);
        Assert.Equal(request.BurntByAvatarId, projected.BurntByAvatarId);
        Assert.Equal(request.Web3TokenId, projected.Web3TokenId);
        Assert.Equal(request.TokenAddress, projected.TokenAddress);
        // The signer is the burner's proven wallet, never caller-supplied signing material.
        Assert.Equal("proven-private-key", projected.OwnerPrivateKey);
        Assert.Equal("proven-public-key", projected.OwnerPublicKey);
        Assert.Null(projected.OwnerSeedPhrase);
        Assert.Equal("proven-address", projected.FromWalletAddress);
        Assert.NotSame(request, projected);
    }

    [Fact]
    public void MissingBurnRequestOrBurnWalletIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => WalletManager.CreateProviderTokenBurnRequest(null!, new NextGenSoftware.OASIS.API.Core.Objects.ProviderWallet()));
        Assert.Throws<ArgumentNullException>(() => WalletManager.CreateProviderTokenBurnRequest(new BurnWeb4TokenRequest
            { OwnerPrivateKey = "", OwnerPublicKey = "", OwnerSeedPhrase = "" }, null!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task InvalidAmountsNeverReachProviderLookup(int amount)
    {
        // No provider manager exists: reaching provider lookup would throw.
        var manager = (WalletManager)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WalletManager));
        var request = new BurnWeb4TokenRequest
        { Amount = amount, OwnerPrivateKey = "", OwnerPublicKey = "", OwnerSeedPhrase = "" };
        foreach (var result in new[] { manager.BurnToken(Guid.NewGuid(), request), await manager.BurnTokenAsync(Guid.NewGuid(), request) })
        {
            Assert.True(result.IsError);
            Assert.Null(result.Result);
            Assert.Contains("positive burn amount", result.Message);
        }
    }
}
