using EosSharp.Core.Helpers;
using EosSharp.Core.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.TelosOASIS.UnitTests;

/// <summary>Telos runs on the EOSIO code: the same rules, in TLOS and under its own name. The chain is a stub on 127.0.0.1.</summary>
[TestClass]
public class TelosTransferTests
{
    private const string ServerAccount = "srvacct";

    private static TelosOASIS Provider(LocalEosioStub chain, string? serverAccount = ServerAccount)
        => new(chain.Url, serverAccount!, chain.ChainId, CryptoHelper.GenerateKeyPair().PrivateKey);

    private static string Receipt(string status, int block) => $"{{\"id\":\"{LocalEosioStub.TransactionId}\",\"block_num\":{block},\"trx\":{{\"receipt\":{{\"status\":\"{status}\"}}}}}}";

    [TestMethod]
    [DataRow("executed", 100, BridgeTransactionStatus.Completed)]
    [DataRow("executed", 101, BridgeTransactionStatus.Pending)]
    [DataRow("executed", 0, BridgeTransactionStatus.Pending)]
    [DataRow("delayed", 90, BridgeTransactionStatus.Pending)]
    [DataRow("soft_fail", 90, BridgeTransactionStatus.Failed)]
    [DataRow("hard_fail", 90, BridgeTransactionStatus.Failed)]
    [DataRow("expired", 90, BridgeTransactionStatus.Expired)]
    public async Task ATransactionIsCompletedOnlyInABlockThatCannotBeUndone(string receipt, int block, BridgeTransactionStatus expected)
    {
        using var chain = new LocalEosioStub { LastIrreversibleBlock = 100, Transaction = (200, Receipt(receipt, block)) };
        var status = await Provider(chain).GetTransactionStatusAsync(LocalEosioStub.TransactionId);
        Assert.IsFalse(status.IsError, status.Message);
        Assert.AreEqual(expected, status.Result);
    }

    [TestMethod]
    public async Task ATransactionTheChainDoesNotKnowIsNotCompleted()
    {
        using var chain = new LocalEosioStub { Transaction = (500, "{\"code\":500,\"message\":\"Internal Service Error\",\"error\":{\"code\":3040011,\"name\":\"tx_not_found\"}}") };
        var status = await Provider(chain).GetTransactionStatusAsync(LocalEosioStub.TransactionId);
        Assert.IsFalse(status.IsError, status.Message);
        Assert.AreEqual(BridgeTransactionStatus.NotFound, status.Result);
    }

    [TestMethod]
    [DataRow(404, "{\"code\":404,\"message\":\"Not Found\"}")]
    [DataRow(200, "{\"id\":\"another-transaction\",\"block_num\":1,\"trx\":{\"receipt\":{\"status\":\"executed\"}}}")]
    [DataRow(200, "{\"trx\":{}}")]
    public async Task ANodeThatCannotSayIsAnError(int httpStatus, string body)
    {
        using var chain = new LocalEosioStub { Transaction = (httpStatus, body) };
        var status = await Provider(chain).GetTransactionStatusAsync(LocalEosioStub.TransactionId);
        Assert.IsTrue(status.IsError);
        Assert.AreNotEqual(BridgeTransactionStatus.Completed, status.Result);
    }

    [TestMethod]
    public async Task WhatOnlyAServerAccountCouldSignIsRefused()
    {
        using var chain = new LocalEosioStub();
        var provider = Provider(chain);
        var outcomes = await UnsupportedTransferChecks.NftCalls(provider);
        foreach (var key in new[] { null, UnsupportedTransferChecks.OwnerKey })
            outcomes.Add(UnsupportedTransferChecks.Read("LockToken", await provider.LockTokenAsync(new LockWeb3TokenRequest { TokenAddress = "token", Amount = 1m, FromWalletAddress = "aliceaccount", FromWalletPrivateKey = key, LockId = Guid.NewGuid() })));
        outcomes.Add(UnsupportedTransferChecks.Read("UnlockToken", await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { TokenAddress = "token", LockId = Guid.NewGuid() })));
        outcomes.Add(UnsupportedTransferChecks.Read("MintToken", await provider.MintTokenAsync(new MintWeb3TokenRequest { TokenAddress = "token", ToWalletAddress = "aliceaccount", Amount = 1m })));
        outcomes.Add(UnsupportedTransferChecks.Read("Deposit", await provider.DepositAsync(1m, "aliceaccount")));
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("TelosOASIS", outcomes, chain.Pushes));
    }

    [TestMethod]
    public async Task AWithdrawalIsSignedByTheSenderAndGoesToTheConfiguredAccount()
    {
        using var chain = new LocalEosioStub();
        var sender = CryptoHelper.GenerateKeyPair();
        var withdrawal = await Provider(chain).WithdrawAsync(1.5m, "aliceaccount", sender.PrivateKey);
        Assert.IsFalse(withdrawal.IsError, withdrawal.Message);
        Assert.AreEqual(LocalEosioStub.TransactionId, withdrawal.Result.TransactionId);
        CollectionAssert.AreEqual(new[] { "aliceaccount" }, chain.Actors.ToList());
        CollectionAssert.AreEqual(new[] { (await new DefaultSignProvider(sender.PrivateKey).GetAvailableKeys()).Single() }, chain.OfferedKeys.ToList());
        CollectionAssert.AreEqual(new[] { LocalEosioStub.EosName(ServerAccount) }, chain.Recipients.ToList());
        CollectionAssert.AreEqual(new[] { "15000 TLOS" }, chain.Quantities.ToList());
    }

    [TestMethod]
    [DataRow(ServerAccount, null)]
    [DataRow(ServerAccount, "")]
    [DataRow(null, "5KQwrPbwdL6PhXujxW37FSSQZ1JiwsST4cqQzDeyXtP79zkvFD3")]
    [DataRow("", "5KQwrPbwdL6PhXujxW37FSSQZ1JiwsST4cqQzDeyXtP79zkvFD3")]
    public async Task AWithdrawalWithoutAKeyOrAnAccountToReceiveItIsNotSent(string? serverAccount, string? key)
    {
        using var chain = new LocalEosioStub();
        var withdrawal = await Provider(chain, serverAccount).WithdrawAsync(1m, "aliceaccount", key!);
        Assert.IsTrue(withdrawal.IsError);
        Assert.AreEqual(0, chain.Pushes);
        Assert.AreEqual(0, chain.OfferedKeys.Count);
    }

    [TestMethod]
    public async Task APaymentByAddressIsNeverPushedUnsigned()
    {
        using var chain = new LocalEosioStub();
        var payment = await Provider(chain).SendTransactionAsync("aliceaccount", "bobaccount11", 1m, "memo");
        Assert.IsTrue(payment.IsError);
        Assert.AreEqual(0, chain.Pushes);
    }
}
