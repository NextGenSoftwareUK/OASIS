using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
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

/// <summary>A lock must be undoable by its owner, so only providers that lock an amount under a lock id
/// (the id-bound escrow capability) may lock. A legacy lock-all provider is refused even when the request
/// carries no escrow fields at all.</summary>
public sealed class WalletLockEscrowRequiredTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LockWithoutEscrowFieldsOnANonEscrowProviderIsRefused(bool asynchronous)
    {
        var provider = new Mock<IOASISBlockchainStorageProvider>();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.HashgraphOASIS));
        var unsafeSuccess = new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = "must-never-be-submitted" });
        provider.Setup(p => p.LockToken(It.IsAny<ILockWeb3TokenRequest>())).Returns(unsafeSuccess);
        provider.Setup(p => p.LockTokenAsync(It.IsAny<ILockWeb3TokenRequest>())).ReturnsAsync(unsafeSuccess);
        var dna = new OASISDNA();
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(provider.Object);
        var manager = new WalletManager(null, dna, providers);
        var request = new LockWeb4TokenRequest
        {
            ProviderType = new EnumValue<ProviderType>(ProviderType.HashgraphOASIS),
            TokenAddress = "0xtoken", LockedByAvatarId = Guid.NewGuid()
        };

        var result = asynchronous ? await manager.LockTokenAsync(request.LockedByAvatarId, request) : manager.LockToken(request.LockedByAvatarId, request);

        Assert.True(result.IsError);
        Assert.Null(result.Result);
        Assert.Equal("OASIS_ESCROW_CAPABILITY_REQUIRED", result.ErrorCode);
        provider.Verify(p => p.LockToken(It.IsAny<ILockWeb3TokenRequest>()), Times.Never);
        provider.Verify(p => p.LockTokenAsync(It.IsAny<ILockWeb3TokenRequest>()), Times.Never);
    }
}
