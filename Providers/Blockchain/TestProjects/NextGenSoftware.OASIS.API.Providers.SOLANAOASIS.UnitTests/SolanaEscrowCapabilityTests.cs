using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.Common;
using Solnet.Rpc;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.UnitTests;

// Solana has no reviewed escrow program: a lock moved a fixed amount to the configured account and an unlock paid a fixed
// amount back out of it with no record of a lock. Every escrow operation, and the bridge legs built on them, must refuse
// with the escrow capability error before the provider is activated or anything is read or sent.
[TestClass]
public sealed class SolanaEscrowCapabilityTests
{
    private const string Capability="OASIS_ESCROW_CAPABILITY_REQUIRED";

    [DataTestMethod]
    [DataRow(false,false)] [DataRow(true,false)] [DataRow(false,true)] [DataRow(true,true)]
    public async Task TokenLockAndUnlockAreRefusedWithNoRpc(bool synchronous,bool activated)
    {
        var (provider,rpc)=Fixture(activated);var owner=new Account();var mint=new Account().PublicKey.Key;
        var locking=new LockWeb3TokenRequest{LockId=Guid.NewGuid(),LockedByAvatarId=Guid.NewGuid(),TokenAddress=mint,Amount=1,
            FromWalletAddress=owner.PublicKey.Key,FromWalletPrivateKey=owner.PrivateKey.Key};
        var unlocking=new UnlockWeb3TokenRequest{LockId=Guid.NewGuid(),UnlockedByAvatarId=Guid.NewGuid(),TokenAddress=mint};
        var locked=synchronous ? provider.LockToken(locking):await provider.LockTokenAsync(locking);
        var unlocked=synchronous ? provider.UnlockToken(unlocking):await provider.UnlockTokenAsync(unlocking);
        AssertRefused(locked);AssertRefused(unlocked);Assert.AreEqual(0,rpc.Calls);
    }

    [DataTestMethod]
    [DataRow(false,false)] [DataRow(true,false)] [DataRow(false,true)] [DataRow(true,true)]
    public async Task NftLockAndUnlockAreRefusedWithNoRpc(bool synchronous,bool activated)
    {
        var (provider,rpc)=Fixture(activated);var mint=new Account().PublicKey.Key;
        var locking=new LockWeb3NFTRequest{NFTTokenAddress=mint,Web3NFTId=Guid.NewGuid(),LockedByAvatarId=Guid.NewGuid()};
        var unlocking=new UnlockWeb3NFTRequest{NFTTokenAddress=mint,Web3NFTId=Guid.NewGuid(),UnlockedByAvatarId=Guid.NewGuid()};
        var locked=synchronous ? provider.LockNFT(locking):await provider.LockNFTAsync(locking);
        var unlocked=synchronous ? provider.UnlockNFT(unlocking):await provider.UnlockNFTAsync(unlocking);
        AssertRefused(locked);AssertRefused(unlocked);Assert.AreEqual(0,rpc.Calls);
    }

    [DataTestMethod]
    [DataRow("token-withdraw")] [DataRow("nft-withdraw")] [DataRow("nft-deposit")]
    public async Task BridgeLegsThatNeedAnEscrowAreRefusedWithNoRpc(string leg)
    {
        var (provider,rpc)=Fixture(true);var sender=new Account();var mint=new Account().PublicKey.Key;
        var result=leg switch
        {
            "token-withdraw"=>await provider.WithdrawAsync(1.5m,sender.PublicKey.Key,sender.PrivateKey.Key),
            "nft-withdraw"=>await provider.WithdrawNFTAsync(mint,mint,sender.PublicKey.Key,sender.PrivateKey.Key),
            _=>await provider.DepositNFTAsync(mint,mint,sender.PublicKey.Key,"source-transaction")
        };
        Assert.IsTrue(result.IsError);Assert.AreEqual(Capability,result.ErrorCode,result.Message);Assert.AreEqual(0,rpc.Calls);
        Assert.IsFalse(result.Result.IsSuccessful);Assert.AreEqual(string.Empty,result.Result.TransactionId);
        Assert.AreEqual(BridgeTransactionStatus.Canceled,result.Result.Status);
        Assert.IsFalse(result.Message.Contains(sender.PrivateKey.Key));
    }

    private static void AssertRefused<T>(OASISResult<T> result)
    {
        Assert.IsTrue(result.IsError);Assert.IsFalse(result.IsSaved);Assert.IsNull(result.Result);
        Assert.AreEqual(Capability,result.ErrorCode,result.Message);
    }

    private static (SolanaOASIS Provider,SolanaNativeTokenTests.TokenRpc Rpc) Fixture(bool activated)
    {
        var configured=new Account();var provider=new SolanaOASIS("http://127.0.0.1:1",configured.PrivateKey.Key,configured.PublicKey.Key);
        var rpc=DispatchProxy.Create<IRpcClient,SolanaNativeTokenTests.TokenRpc>();
        typeof(SolanaOASIS).GetField("_rpcClient",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(provider,rpc);
        provider.IsProviderActivated=activated;
        return(provider,(SolanaNativeTokenTests.TokenRpc)(object)rpc);
    }
}
