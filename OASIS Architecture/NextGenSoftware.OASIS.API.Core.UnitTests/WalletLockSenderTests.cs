using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A token lock moves tokens out of a wallet, so it follows the send rule: it leaves only from a proven
/// wallet (one OASIS holds the private key for) of the locking avatar, and the provider signs with that wallet's
/// stored key. A watch-only wallet, another avatar's address or a key that is not the wallet's own never reaches the
/// provider.</summary>
public sealed class WalletLockSenderTests
{
    private static (UnlockCallerRig Rig, List<ILockWeb3TokenRequest> Locked) Build()
    {
        var rig = new UnlockCallerRig(ProviderType.HashgraphOASIS);
        var locked = new List<ILockWeb3TokenRequest>();
        OASISResult<ITransactionResponse> Submit(ILockWeb3TokenRequest r)
        {
            locked.Add(r);
            return new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "lock-hash" });
        }
        rig.Chain.Setup(p => p.LockToken(It.IsAny<ILockWeb3TokenRequest>())).Returns((ILockWeb3TokenRequest r) => Submit(r));
        rig.Chain.Setup(p => p.LockTokenAsync(It.IsAny<ILockWeb3TokenRequest>())).Returns((ILockWeb3TokenRequest r) => Task.FromResult(Submit(r)));
        return (rig, locked);
    }

    private static LockWeb4TokenRequest Lock(Guid lockedBy, string? from, string? key) => new()
    {
        ProviderType = new EnumValue<ProviderType>(ProviderType.HashgraphOASIS), LockedByAvatarId = lockedBy,
        LockId = Guid.NewGuid(), Amount = 5, EscrowContractAddress = "0.0.9001", TokenAddress = "0.0.3001",
        FromWalletAddress = from!, FromWalletPrivateKey = key!
    };

    private static async Task<OASISResult<ITransactionResponse>> Run(WalletManager manager, Guid caller, LockWeb4TokenRequest request, bool synchronous)
        => synchronous ? manager.LockToken(caller, request) : await manager.LockTokenAsync(caller, request);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALockFromAnotherAvatarsWalletIsRefused(bool synchronous)
    {
        var (rig, locked) = Build();
        using var _ = rig;
        var caller = Guid.NewGuid();
        var other = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-key");
        rig.AddWallet(other, "0.0.2002", "other-key");

        var result = await Run(rig.Manager, caller, Lock(caller, "0.0.2002", "any-key"), synchronous);

        Assert.True(result.IsError);
        Assert.Equal(KeyManager.WalletOwnershipNotProvenErrorCode, result.ErrorCode);
        Assert.Empty(locked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALockFromAWatchOnlyWalletIsRefused(bool synchronous)
    {
        var (rig, locked) = Build();
        using var _ = rig;
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-key");
        rig.AddWallet(caller, "0.0.7007", null);

        var result = await Run(rig.Manager, caller, Lock(caller, "0.0.7007", "caller-supplied-key"), synchronous);

        Assert.True(result.IsError);
        Assert.Empty(locked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASuppliedKeyThatIsNotTheWalletsOwnKeyIsRefused(bool synchronous)
    {
        var (rig, locked) = Build();
        using var _ = rig;
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-key");

        var result = await Run(rig.Manager, caller, Lock(caller, "0.0.1001", "some-other-key"), synchronous);

        Assert.True(result.IsError);
        Assert.Equal(KeyManager.WalletOwnershipNotProvenErrorCode, result.ErrorCode);
        Assert.Empty(locked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALockWithNoSenderLeavesFromTheDefaultProvenWalletSignedWithItsStoredKey(bool synchronous)
    {
        var (rig, locked) = Build();
        using var _ = rig;
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.1001", "caller-key");
        rig.AddWallet(caller, "0.0.7007", null);

        var result = await Run(rig.Manager, caller, Lock(caller, null, null), synchronous);

        Assert.False(result.IsError, result.Message);
        var submitted = Assert.Single(locked);
        Assert.Equal("0.0.1001", submitted.FromWalletAddress);
        Assert.Equal("caller-key", submitted.FromWalletPrivateKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALockWithNoProvenWalletIsRefused(bool synchronous)
    {
        var (rig, locked) = Build();
        using var _ = rig;
        var caller = Guid.NewGuid();
        rig.AddWallet(caller, "0.0.7007", null);

        var result = await Run(rig.Manager, caller, Lock(caller, null, "caller-supplied-key"), synchronous);

        Assert.True(result.IsError);
        Assert.Empty(locked);
    }
}
