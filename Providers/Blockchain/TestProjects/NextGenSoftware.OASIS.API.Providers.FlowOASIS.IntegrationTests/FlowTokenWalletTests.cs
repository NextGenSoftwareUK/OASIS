using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS.IntegrationTests;

/// <summary>
/// Real-backend tests for the Flow wallet methods (balance, transaction status, key generation). Balance and status run
/// against the disposable Flow emulator fixture (OASIS_FLOW_ACCESS_NODE / OASIS_FLOW_SERVICE_ADDRESS, loopback only);
/// key generation needs no backend.
/// </summary>
[TestClass, DoNotParallelize]
public sealed class FlowTokenWalletTests
{
    private sealed class BalanceRequest : NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests.IGetWeb3WalletBalanceRequest
    {
        public string WalletAddress { get; set; } = "";
    }

    private sealed class TxRequest : NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests.IGetWeb3TransactionsRequest
    {
        public string WalletAddress { get; set; } = "";
    }

    private static (string node, string account) Emulator()
    {
        var node = Environment.GetEnvironmentVariable("OASIS_FLOW_ACCESS_NODE");
        var account = Environment.GetEnvironmentVariable("OASIS_FLOW_SERVICE_ADDRESS");
        if (string.IsNullOrWhiteSpace(node) || string.IsNullOrWhiteSpace(account))
            Assert.Fail("The CI job must provide the disposable Flow emulator fixture.");
        Assert.IsTrue(new Uri(node!).IsLoopback);
        return (node!, account!);
    }

    [TestMethod]
    public async Task GenerateKeyPairReturnsP256KeyMaterial()
    {
        var a = await new FlowOASIS().GenerateKeyPairAsync();
        var b = await new FlowOASIS().GenerateKeyPairAsync();
        Assert.IsFalse(a.IsError, a.Message);
        Assert.AreEqual(64, a.Result.PrivateKey.Length);
        Assert.AreEqual(128, a.Result.PublicKey.Length);
        Assert.AreNotEqual(a.Result.PrivateKey, b.Result.PrivateKey);
    }

    [TestMethod]
    public async Task GetBalanceReadsServiceAccountFromEmulator()
    {
        var (node, account) = Emulator();
        var result = await new FlowOASIS(node).GetBalanceAsync(new BalanceRequest { WalletAddress = account });
        Assert.IsFalse(result.IsError, result.Message);
        Assert.IsTrue(result.Result > 0, "The emulator service account is funded.");
    }

    [TestMethod]
    public async Task GetTransactionStatusReportsNotFoundForUnknownTransaction()
    {
        var (node, _) = Emulator();
        var result = await new FlowOASIS(node).GetTransactionStatusAsync(new string('0', 64));
        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(BridgeTransactionStatus.NotFound, result.Result);
    }

    private sealed class SendRequest : NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests.ISendWeb3TokenRequest
    {
        public Guid Web3TokenId { get; set; }
        public string FromTokenAddress { get; set; } = "";
        public string FromWalletAddress { get; set; } = "";
        public string ToWalletAddress { get; set; } = "";
        public decimal Amount { get; set; }
        public string MemoText { get; set; } = "";
        public string OwnerPublicKey { get; init; } = "";
        public string OwnerPrivateKey { get; init; } = "";
        public string OwnerSeedPhrase { get; init; } = "";
    }

    [TestMethod]
    public async Task SendTokenSealsAFlowTransferOnTheEmulator()
    {
        var (node, account) = Emulator();
        var key = Environment.GetEnvironmentVariable("OASIS_FLOW_SERVICE_KEY");
        Assert.IsFalse(string.IsNullOrWhiteSpace(key));
        var provider = new FlowOASIS(node);
        var before = (await provider.GetBalanceAsync(new BalanceRequest { WalletAddress = account })).Result;
        // The emulator service account pays itself 1 FLOW: the transfer must seal and report Completed.
        var sent = await provider.SendTokenAsync(new SendRequest { FromWalletAddress = account, ToWalletAddress = account, Amount = 1m, OwnerPrivateKey = key! });
        Assert.IsFalse(sent.IsError, sent.Message);
        var status = await provider.GetTransactionStatusAsync(sent.Result.TransactionResult);
        Assert.AreEqual(BridgeTransactionStatus.Completed, status.Result);
        var after = (await provider.GetBalanceAsync(new BalanceRequest { WalletAddress = account })).Result;
        Assert.IsTrue(after <= before, "Only the transaction fee may leave the account.");

        // The transfer just sealed must appear in the account's FlowToken history.
        var history = await provider.GetTransactionsAsync(new TxRequest { WalletAddress = account });
        Assert.IsFalse(history.IsError, history.Message);
        Assert.IsTrue(history.Result.Any(t => t.Description.Contains(sent.Result.TransactionResult) && t.Amount == 1d),
            $"tx {sent.Result.TransactionResult} not in history of {account}: " + string.Join(" | ", history.Result.Select(t => $"{t.Description} {t.FromWalletAddress}->{t.ToWalletAddress} {t.Amount}")) + $" ({history.Message})");
    }
}
