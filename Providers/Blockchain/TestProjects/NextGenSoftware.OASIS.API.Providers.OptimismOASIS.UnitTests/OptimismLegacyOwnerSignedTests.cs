using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Signer;
using Nethereum.Web3.Accounts;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.OptimismOASIS.UnitTests;

// The legacy Optimism provider signs a token operation only with the key of the wallet it acts for, bound to its chain,
// and never with its configured key; operations it has no reviewed escrow for are refused. Each test runs the provider
// against an in-test JSON-RPC endpoint (no node, no chain) that records every signed raw transaction, so the signer and
// chain id are recovered from what was actually submitted. Keys are generated per run and never printed.
[TestClass, DoNotParallelize]
public sealed class OptimismLegacyOwnerSignedTests
{
    private static readonly BigInteger Chain = 31337;
    private static readonly string HotKey = NewKey();
    private static readonly string HotAddress = AddressOf(HotKey);
    private static readonly string Token = "0x" + new string('5', 40);
    private static readonly string Recipient = "0x" + new string('b', 40);
    private static readonly string DecimalsSelector = FakeEvmRpc.Selector("decimals()");
    private static readonly string TransferSelector = FakeEvmRpc.Selector("transfer(address,uint256)");
    private static readonly string BurnSelector = FakeEvmRpc.Selector("burn(uint256)");

    private static string NewKey() => EthECKey.GenerateKey().GetPrivateKeyAsBytes().ToHexCompact().PadLeft(64, '0');
    private static string AddressOf(string key) => new Account(key, Chain).Address;

    private static async Task<OptimismOASIS_Legacy> Provider(FakeEvmRpc rpc)
    {
        rpc.Call = (_, data) => data.StartsWith("0x" + DecimalsSelector) ? FakeEvmRpc.Word(18) : FakeEvmRpc.Word(BigInteger.Parse("9000000000000000000"));
        var provider = new OptimismOASIS_Legacy(rpc.Url, Chain.ToString(), HotKey, "0x" + new string('c', 40));
        var activation = await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError, activation.Message);
        return provider;
    }

    [TestMethod]
    public async Task TokenSendIsSignedForThisChainByTheSendingWalletsKey()
    {
        await using var rpc = new FakeEvmRpc(Chain);
        var provider = await Provider(rpc);
        var owner = NewKey();
        var result = await provider.SendTokenAsync(new SendWeb3TokenRequest { FromWalletAddress = AddressOf(owner), OwnerPrivateKey = owner, FromTokenAddress = Token, ToWalletAddress = Recipient, Amount = 2.5m });
        Assert.IsFalse(result.IsError, result.Message);
        var sent = rpc.Submitted.Single();
        Assert.AreEqual(AddressOf(owner), sent.Sender, true, "the sending wallet's key signs");
        Assert.AreEqual(Chain, sent.ChainId, "the signature is bound to this chain");
        Assert.AreEqual(Token, sent.To, true);
        Assert.AreEqual("0x" + TransferSelector + FakeEvmRpc.Word(Recipient)[2..] + FakeEvmRpc.Word(BigInteger.Parse("2500000000000000000"))[2..], sent.Data, true);
    }

    [TestMethod]
    public async Task TokenSendWithAKeyForAnotherWalletIsRefusedBeforeRpc()
    {
        await using var rpc = new FakeEvmRpc(Chain);
        var provider = await Provider(rpc);
        var before = rpc.Methods.Count;
        var result = await provider.SendTokenAsync(new SendWeb3TokenRequest { FromWalletAddress = HotAddress, OwnerPrivateKey = NewKey(), FromTokenAddress = Token, ToWalletAddress = Recipient, Amount = 1m });
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(before, rpc.Methods.Count, "the refusal comes before any RPC");
    }

    [TestMethod]
    public async Task BurnTakesExactlyTheRequestedAmountWithTheOwnersKey()
    {
        await using var rpc = new FakeEvmRpc(Chain);
        var provider = await Provider(rpc);
        var owner = NewKey();
        var result = await provider.BurnTokenAsync(new BurnWeb3TokenRequest { OwnerPublicKey = "", OwnerSeedPhrase = "", OwnerPrivateKey = owner, FromWalletAddress = AddressOf(owner), TokenAddress = Token, Amount = 1.5m });
        Assert.IsFalse(result.IsError, result.Message);
        var sent = rpc.Submitted.Single();
        Assert.AreEqual(AddressOf(owner), sent.Sender, true);
        Assert.AreEqual(Chain, sent.ChainId);
        Assert.AreEqual("0x" + BurnSelector + FakeEvmRpc.Word(BigInteger.Parse("1500000000000000000"))[2..], sent.Data, true, "burns 1.5 tokens, not the balance");
    }

    [TestMethod]
    public async Task MintNeverTakesAKeyFromTheRequestMetadata()
    {
        await using var rpc = new FakeEvmRpc(Chain);
        var provider = await Provider(rpc);
        var before = rpc.Methods.Count;
        var result = await provider.MintTokenAsync(new MintWeb3TokenRequest
        {
            MintedByAvatarId = Guid.NewGuid(), TokenAddress = Token, ToWalletAddress = Recipient, Amount = 1m,
            MetaData = new Dictionary<string, string> { ["TokenAddress"] = Token, ["MintToWalletAddress"] = Recipient, ["Amount"] = "1", ["OwnerPrivateKey"] = NewKey() }
        });
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("OWNER_KEY_REQUIRED", result.ErrorCode, result.Message);
        Assert.AreEqual(before, rpc.Methods.Count, "nothing is read or submitted");
    }

    [TestMethod]
    public async Task TokenAndNftEscrowStepsAreRefusedBeforeAnyRpc()
    {
        await using var rpc = new FakeEvmRpc(Chain);
        var provider = await Provider(rpc);
        var owner = NewKey();
        var before = rpc.Methods.Count;
        foreach (var step in new Func<Task<OASISResult<ITransactionResponse>>>[]
                 {
                     () => provider.LockTokenAsync(new LockWeb3TokenRequest { LockedByAvatarId = Guid.NewGuid(), LockId = Guid.NewGuid(), TokenAddress = Token, Amount = 1m, FromWalletAddress = AddressOf(owner), FromWalletPrivateKey = owner }),
                     () => provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { UnlockedByAvatarId = Guid.NewGuid(), LockId = Guid.NewGuid(), TokenAddress = Token })
                 })
        {
            var result = await step();
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("OASIS_ESCROW_CAPABILITY_REQUIRED", result.ErrorCode, result.Message);
        }
        foreach (var step in new Func<Task<OASISResult<IWeb3NFTTransactionResponse>>>[]
                 {
                     () => provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = Token, Web3NFTId = Guid.NewGuid(), LockedByAvatarId = Guid.NewGuid() }),
                     () => provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = Token, Web3NFTId = Guid.NewGuid(), UnlockedByAvatarId = Guid.NewGuid() })
                 })
        {
            var result = await step();
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("OASIS_ESCROW_CAPABILITY_REQUIRED", result.ErrorCode, result.Message);
        }
        foreach (var step in new Func<Task<OASISResult<BridgeTransactionResponse>>>[]
                 {
                     () => provider.WithdrawNFTAsync(Token, "7", AddressOf(owner), owner),
                     () => provider.DepositNFTAsync(Token, "7", Recipient, "0x" + new string('a', 64))
                 })
        {
            var result = await step();
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("OASIS_ESCROW_CAPABILITY_REQUIRED", result.ErrorCode, result.Message);
            Assert.AreEqual(BridgeTransactionStatus.Canceled, result.Result.Status);
        }
        Assert.AreEqual(before, rpc.Methods.Count, "nothing is read or submitted");
    }
}
