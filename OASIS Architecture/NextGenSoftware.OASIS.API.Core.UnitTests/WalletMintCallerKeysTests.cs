using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// A token mint is signed with the minting avatar's own proven keys. WalletManager resolves them for the authenticated
// caller, hands them to the provider for the one call in a copy of the request, and drops them as soon as it returns.
[Collection(ProcessCallerIdentityCollection.Name)]
public sealed class WalletMintCallerKeysTests
{
    private const ProviderType Chain = ProviderType.ArbitrumOASIS;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MintPassesOnlyTheCallersProvenKeysForTheCall(bool asynchronous)
    {
        using var rig = new UnlockCallerRig(Chain);
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0xaaaa000000000000000000000000000000000001", "caller-proven-key");
        rig.AddWallet(caller, "0xaaaa000000000000000000000000000000000002", null);
        UnlockCallerRig.SignIn(caller);
        var request = Request(caller);

        var result = asynchronous ? await rig.Manager.MintTokenAsync(request, Chain) : rig.Manager.MintToken(request, Chain);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(new[] { "caller-proven-key" }, Assert.Single(rig.KeysSeen));
        var sent = Assert.Single(rig.Minted);
        Assert.Equal(request.TokenAddress, sent.TokenAddress);
        Assert.Equal(request.ToWalletAddress, sent.ToWalletAddress);
        Assert.Equal(request.Amount, sent.Amount);
        Assert.Equal(caller, sent.MintedByAvatarId);
        Assert.Null(sent.SigningPrivateKeys);
        Assert.Null(request.SigningPrivateKeys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MintForAnotherAvatarIsRefusedBeforeTheProvider(bool asynchronous)
    {
        using var rig = new UnlockCallerRig(Chain);
        Guid caller = Guid.NewGuid(), other = Guid.NewGuid();
        rig.AddWallet(other, "0xaaaa000000000000000000000000000000000003", "other-proven-key");
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.MintTokenAsync(Request(other), Chain) : rig.Manager.MintToken(Request(other), Chain);

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, result.ErrorCode);
        Assert.Empty(rig.Minted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MintWithNoRequestCallerIsRefusedBeforeTheProvider(bool asynchronous)
    {
        using var scope = new SignedInAvatarScope();
        using var rig = new UnlockCallerRig(Chain);
        var owner = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), Username = "owner" };
        rig.AddWallet(owner.Id, "0xaaaa000000000000000000000000000000000004", "owner-proven-key");
        SignedInAvatarScope.SignIn(owner);

        var result = asynchronous ? await rig.Manager.MintTokenAsync(Request(owner.Id), Chain) : rig.Manager.MintToken(Request(owner.Id), Chain);

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, result.ErrorCode);
        Assert.Empty(rig.Minted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MintByACallerWithOnlyAWatchOnlyWalletIsRefusedBeforeTheProvider(bool asynchronous)
    {
        using var rig = new UnlockCallerRig(Chain);
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0xaaaa000000000000000000000000000000000005", null);
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.MintTokenAsync(Request(caller), Chain) : rig.Manager.MintToken(Request(caller), Chain);

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.OwnerKeyRequiredErrorCode, result.ErrorCode);
        Assert.Empty(rig.Minted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MintKeysAreDroppedWhenTheProviderThrows(bool asynchronous)
    {
        IReadOnlyList<string>? held = null;
        using var rig = new UnlockCallerRig(Chain, mint: r => { held = r.SigningPrivateKeys; throw new InvalidOperationException("chain unavailable"); });
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0xaaaa000000000000000000000000000000000006", "caller-proven-key");
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.MintTokenAsync(Request(caller), Chain) : rig.Manager.MintToken(Request(caller), Chain);

        Assert.True(result.IsError);
        Assert.Equal(new[] { "caller-proven-key" }, Assert.Single(rig.KeysSeen));
        Assert.Null(Assert.Single(rig.Minted).SigningPrivateKeys);
        Assert.Empty(held!);
    }

    [Fact]
    public async Task MintOnAChainThatIsNotRegisteredIsRefused()
    {
        using var rig = new UnlockCallerRig(Chain);
        var caller = Guid.NewGuid();
        UnlockCallerRig.SignIn(caller);

        var result = await rig.Manager.MintTokenAsync(Request(caller), ProviderType.PolygonOASIS);

        Assert.True(result.IsError);
        Assert.Empty(rig.Minted);
    }

    private static MintWeb3TokenRequest Request(Guid mintedBy) => new()
    {
        ProviderType = new EnumValue<ProviderType>(Chain), MintedByAvatarId = mintedBy, Amount = 12.5m,
        TokenAddress = "0xcccc000000000000000000000000000000000001", ToWalletAddress = "0xbbbb000000000000000000000000000000000001"
    };
}
