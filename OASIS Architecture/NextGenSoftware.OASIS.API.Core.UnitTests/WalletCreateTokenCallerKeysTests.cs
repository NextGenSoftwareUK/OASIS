using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// A new token is signed with the creating avatar's own proven keys. WalletManager resolves them for the authenticated
// caller, hands them to the issuer for the one call, and drops them as soon as it returns.
[Collection(ProcessCallerIdentityCollection.Name)]
public sealed class WalletCreateTokenCallerKeysTests
{
    private const ProviderType Chain = ProviderType.SolanaOASIS;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreatePassesTheExactRequestAndOnlyTheCallersProvenKeys(bool asynchronous)
    {
        using var rig = new UnlockCallerRig(Chain);
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "authority-wallet", "caller-proven-key");
        rig.AddWallet(caller, "watched-wallet", null);
        UnlockCallerRig.SignIn(caller);
        var request = Request(caller);

        var result = asynchronous ? await rig.Manager.CreateTokenAsync(request) : rig.Manager.CreateToken(request);

        Assert.False(result.IsError, result.Message);
        Assert.Equal("created-token", result.Result.TokenAddress);
        Assert.Equal(new[] { "caller-proven-key" }, Assert.Single(rig.KeysSeen));
        var sent = Assert.Single(rig.Created);
        Assert.IsNotAssignableFrom<ICreateWeb4TokenRequest>(sent);
        Assert.Equal(caller, sent.CreatedByAvatarId);
        Assert.Equal(request.AuthorityWalletAddress, sent.AuthorityWalletAddress);
        Assert.Equal(request.Decimals, sent.Decimals);
        Assert.Equal(request.InitialSupply, sent.InitialSupply);
        Assert.Equal(request.MemoText, sent.MemoText);
        Assert.Null(sent.SigningPrivateKeys);
        Assert.Null(request.SigningPrivateKeys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateForAnotherAvatarIsRefusedBeforeTheIssuer(bool asynchronous)
    {
        using var rig = new UnlockCallerRig(Chain);
        Guid caller = Guid.NewGuid(), other = Guid.NewGuid();
        rig.AddWallet(other, "authority-wallet", "other-proven-key");
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.CreateTokenAsync(Request(other)) : rig.Manager.CreateToken(Request(other));

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, result.ErrorCode);
        Assert.Empty(rig.Created);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateByACallerWithOnlyAWatchOnlyWalletIsRefusedBeforeTheIssuer(bool asynchronous)
    {
        using var rig = new UnlockCallerRig(Chain);
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "authority-wallet", null);
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.CreateTokenAsync(Request(caller)) : rig.Manager.CreateToken(Request(caller));

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.OwnerKeyRequiredErrorCode, result.ErrorCode);
        Assert.Empty(rig.Created);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateKeysAreDroppedWhenTheIssuerThrows(bool asynchronous)
    {
        IReadOnlyList<string>? held = null;
        using var rig = new UnlockCallerRig(Chain, create: r => { held = r.SigningPrivateKeys; throw new InvalidOperationException("chain unavailable"); });
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "authority-wallet", "caller-proven-key");
        UnlockCallerRig.SignIn(caller);

        var result = asynchronous ? await rig.Manager.CreateTokenAsync(Request(caller)) : rig.Manager.CreateToken(Request(caller));

        Assert.True(result.IsError);
        Assert.Equal(new[] { "caller-proven-key" }, Assert.Single(rig.KeysSeen));
        Assert.Null(Assert.Single(rig.Created).SigningPrivateKeys);
        Assert.Empty(held!);
    }

    private static CreateWeb4TokenRequest Request(Guid createdBy) => new()
    {
        ProviderType = new EnumValue<ProviderType>(Chain), CreatedByAvatarId = createdBy, AuthorityWalletAddress = "authority-wallet",
        Decimals = 6, InitialSupply = 1000m, MemoText = "owned memo"
    };
}
