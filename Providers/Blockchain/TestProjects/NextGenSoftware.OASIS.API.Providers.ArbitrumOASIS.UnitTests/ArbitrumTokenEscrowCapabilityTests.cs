using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.UnitTests;

// The legacy Arbitrum provider has no reviewed escrow: a lock moved the owner's whole balance to the storage contract and
// an unlock paid out from the configured account. Lock and unlock must refuse with the escrow capability error before
// any RPC, so nothing listens on the test host and the provider is never activated.
[TestClass]
public sealed class ArbitrumTokenEscrowCapabilityTests
{
    private const string TestHost = "http://127.0.0.1:18546";
    private const string TestKey = "0x0000000000000000000000000000000000000000000000000000000000000001";
    private const string TestContract = "0x0000000000000000000000000000000000000001";
    private const string Capability = "OASIS_ESCROW_CAPABILITY_REQUIRED";

    private static ArbitrumOASIS NewProvider() => new(TestHost, TestKey, new BigInteger(42161), TestContract);

    [TestMethod]
    public async Task TokenLockReturnsTheEscrowCapabilityErrorWithNoRpc()
    {
        var provider = NewProvider();
        var result = await provider.LockTokenAsync(new LockWeb3TokenRequest
        {
            LockId = Guid.NewGuid(), LockedByAvatarId = Guid.NewGuid(), TokenAddress = "0x" + new string('5', 40),
            FromWalletPrivateKey = TestKey, Amount = 1
        });
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(Capability, result.ErrorCode, result.Message);
        Assert.IsFalse(provider.IsProviderActivated);
        Assert.AreEqual(Capability, provider.LockToken(new LockWeb3TokenRequest { TokenAddress = "0x" + new string('5', 40), Amount = 1 }).ErrorCode);
    }

    [TestMethod]
    public async Task TokenUnlockReturnsTheEscrowCapabilityErrorWithNoRpc()
    {
        var provider = NewProvider();
        var result = await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest
        {
            LockId = Guid.NewGuid(), UnlockedByAvatarId = Guid.NewGuid(), TokenAddress = "0x" + new string('5', 40)
        });
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(Capability, result.ErrorCode, result.Message);
        Assert.IsFalse(provider.IsProviderActivated);
        Assert.AreEqual(Capability, provider.UnlockToken(new UnlockWeb3TokenRequest { TokenAddress = "0x" + new string('5', 40) }).ErrorCode);
    }

    [TestMethod]
    public async Task NftLockAndUnlockReturnTheEscrowCapabilityErrorWithNoRpc()
    {
        var provider = NewProvider();
        var locked = await provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = TestContract, Web3NFTId = Guid.NewGuid(), LockedByAvatarId = Guid.NewGuid() });
        var unlocked = await provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = TestContract, Web3NFTId = Guid.NewGuid(), UnlockedByAvatarId = Guid.NewGuid() });
        Assert.AreEqual(Capability, locked.ErrorCode, locked.Message);
        Assert.AreEqual(Capability, unlocked.ErrorCode, unlocked.Message);
        Assert.IsTrue(locked.IsError && unlocked.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task ExplicitTokenMintWithoutTheMintersKeysIsRefusedWithNoRpc()
    {
        var provider = NewProvider();
        var result = await provider.MintTokenAsync(new MintWeb3TokenRequest { MintedByAvatarId = Guid.NewGuid(), Amount = 1 });
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("OWNER_KEY_REQUIRED", result.ErrorCode, result.Message);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
