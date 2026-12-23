using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// R1-02: releasing escrow pays out, so an unlock must name the lock to release AND run on a provider that can
// check that lock. The pre-fix code only rejected an unlock when an explicit escrow field was supplied, so an
// unlock with no lock id went straight to the provider (which paid out with no lock record). These tests fail
// against the pre-fix code, where the provider's unlock method is reached with an empty lock id.
public sealed class WalletUnlockLockIdTests
{
    private static (WalletManager manager, Mock<IOASISBlockchainStorageProvider> provider) Build(bool escrowCapable)
    {
        var provider = new Mock<IOASISBlockchainStorageProvider>();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.HashgraphOASIS));
        var unsafeSuccess = new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "must-never-be-submitted" });
        provider.Setup(p => p.UnlockToken(It.IsAny<IUnlockWeb3TokenRequest>())).Returns(unsafeSuccess);
        provider.Setup(p => p.UnlockTokenAsync(It.IsAny<IUnlockWeb3TokenRequest>())).ReturnsAsync(unsafeSuccess);
        if (escrowCapable) provider.As<IOASISIdBoundTokenEscrowProvider>();

        var dna = new OASISDNA();
        var providers = new ProviderManager(null, dna); providers.RegisterProvider(provider.Object);
        return (new WalletManager(null, dna, providers), provider);
    }

    private static readonly Guid Caller = Guid.NewGuid();

    private static UnlockWeb4TokenRequest Request(Guid lockId) => new UnlockWeb4TokenRequest
    {
        ProviderType = new EnumValue<ProviderType>(ProviderType.HashgraphOASIS),
        LockId = lockId
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockWithNoLockIdNeverReachesAnEscrowCapableProvider(bool asynchronous)
    {
        var (manager, provider) = Build(escrowCapable: true);
        var request = Request(Guid.Empty);

        var result = asynchronous ? await manager.UnlockTokenAsync(Caller, request) : manager.UnlockToken(Caller, request);

        Assert.True(result.IsError);
        Assert.Equal("OASIS_ESCROW_LOCK_ID_REQUIRED", result.ErrorCode);
        provider.Verify(p => p.UnlockToken(It.IsAny<IUnlockWeb3TokenRequest>()), Times.Never);
        provider.Verify(p => p.UnlockTokenAsync(It.IsAny<IUnlockWeb3TokenRequest>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnlockOnALegacyProviderNeverReachesTheProvider(bool asynchronous)
    {
        var (manager, provider) = Build(escrowCapable: false);
        var request = Request(Guid.NewGuid());

        var result = asynchronous ? await manager.UnlockTokenAsync(Caller, request) : manager.UnlockToken(Caller, request);

        Assert.True(result.IsError);
        Assert.Equal("OASIS_ESCROW_CAPABILITY_REQUIRED", result.ErrorCode);
        provider.Verify(p => p.UnlockToken(It.IsAny<IUnlockWeb3TokenRequest>()), Times.Never);
        provider.Verify(p => p.UnlockTokenAsync(It.IsAny<IUnlockWeb3TokenRequest>()), Times.Never);
    }

    [Fact]
    public async Task UnlockWithALockIdOnAnEscrowCapableProviderReachesTheProvider()
    {
        // The release is signed with the signed-in owner's own proven key.
        using var rig = new UnlockCallerRig();
        var owner = Guid.NewGuid();
        rig.AddWallet(owner, "0.0.1001", "owner-proven-key");
        UnlockCallerRig.SignIn(owner);
        var request = Request(Guid.NewGuid());
        request.UnlockedByAvatarId = owner;

        var result = await rig.Manager.UnlockTokenAsync(owner, request);

        Assert.False(result.IsError, result.Message);
        rig.Chain.Verify(p => p.UnlockTokenAsync(It.IsAny<IUnlockWeb3TokenRequest>()), Times.Once);
    }
}
