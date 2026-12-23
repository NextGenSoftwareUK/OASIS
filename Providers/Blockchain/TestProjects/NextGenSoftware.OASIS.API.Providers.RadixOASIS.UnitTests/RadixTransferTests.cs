using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Providers.TestSupport;
using NextGenSoftware.OASIS.API.Providers.RadixOASIS.Infrastructure.Helpers;

namespace NextGenSoftware.OASIS.API.Providers.RadixOASIS.UnitTests;

/// <summary>A Radix send is signed by the wallet's own key; the provider's configured account never pays for a caller.</summary>
[TestClass]
public class RadixTransferTests
{
    private const byte Stokenet = 2;
    private static readonly string OperatorKey = new('1', 64);
    private static readonly string OwnerKey = new('2', 64);
    private static readonly string OtherKey = new('3', 64);

    private static string Address(string key)
    {
        using var privateKey = RadixBridgeHelper.GetPrivateKeyFromHex(key);
        return RadixBridgeHelper.AccountAddress(privateKey, Stokenet);
    }

    private static RecordingEndpoint Gateway(string submitReply = "{\"duplicate\":false}") => new((path, _) => path switch
    {
        "/state/entity/page/fungibles" => $"{{\"items\":[{{\"resource_address\":\"{RadixBridgeHelper.StokeNetXrdAddress}\",\"amount\":\"1000\"}}]}}",
        "/status/gateway-status" => "{\"ledger_state\":{\"epoch\":100}}",
        "/transaction/submit" => submitReply,
        _ => "{}"
    });

    private static RadixOASIS Provider(RecordingEndpoint gateway) => new(gateway.Url, Stokenet, Address(OperatorKey), OperatorKey);

    private static SendWeb3TokenRequest Send(string? key, string? token = null) => new()
    {
        FromWalletAddress = Address(OwnerKey), ToWalletAddress = Address(OtherKey), Amount = 1m, FromTokenAddress = token, OwnerPrivateKey = key
    };

    [TestMethod]
    public async Task ASendIsSignedByTheOwnersKey()
    {
        using var gateway = Gateway();
        using var provider = Provider(gateway);
        var sent = await provider.SendTokenAsync(Send(OwnerKey));
        Assert.IsFalse(sent.IsError, sent.Message);
        var submitted = gateway.Requests.Where(request => request.Path == "/transaction/submit").ToList();
        Assert.AreEqual(1, submitted.Count);
        var payload = System.Text.Json.Nodes.JsonNode.Parse(submitted[0].Body)!["notarized_transaction_hex"]!.GetValue<string>();
        using var transaction = RadixEngineToolkit.NotarizedTransactionV1.FromPayloadBytes(Convert.FromHexString(payload));
        using var signed = transaction.SignedIntent();
        using var intent = signed.Intent();
        using var signer = RadixEngineToolkit.Address.PreallocatedAccountAddressFromPublicKey(intent.Header().notaryPublicKey, Stokenet);
        Assert.AreEqual(Address(OwnerKey), signer.AddressString());
        Assert.AreEqual(transaction.IntentHash().AsStr(), sent.Result.TransactionResult);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("  ")]
    public async Task ASendWithoutTheOwnersKeyIsRefusedBeforeAnyRequest(string? key)
    {
        using var gateway = Gateway();
        using var provider = Provider(gateway);
        var sent = await provider.SendTokenAsync(Send(key));
        Assert.IsTrue(sent.IsError);
        Assert.AreEqual("OWNER_KEY_REQUIRED", sent.ErrorCode);
        Assert.IsNull(sent.Result);
        Assert.AreEqual(0, gateway.Requests.Count);
    }

    [TestMethod]
    [DataRow("3333333333333333333333333333333333333333333333333333333333333333")]
    [DataRow("1111111111111111111111111111111111111111111111111111111111111111")]
    [DataRow("not-a-key-but-secret")]
    public async Task AKeyThatDoesNotControlTheSendersAddressSendsNothing(string key)
    {
        using var gateway = Gateway();
        using var provider = Provider(gateway);
        var sent = await provider.SendTokenAsync(Send(key));
        Assert.IsTrue(sent.IsError);
        Assert.IsFalse($"{sent.Message}{sent.Exception}".Contains(key));
        Assert.AreEqual(0, gateway.Requests.Count);

        var withdrawn = await provider.WithdrawAsync(1m, Address(OwnerKey), key);
        Assert.IsTrue(withdrawn.IsError);
        Assert.IsFalse($"{withdrawn.Message}{withdrawn.Exception}".Contains(key));
        Assert.AreEqual(0, gateway.Requests.Count);
    }

    [TestMethod]
    public async Task ASubmittedTransferIsPendingUntilTheLedgerCommitsIt()
    {
        using var gateway = Gateway();
        using var provider = Provider(gateway);
        var withdrawn = await provider.WithdrawAsync(1m, Address(OwnerKey), OwnerKey);
        Assert.IsFalse(withdrawn.IsError, withdrawn.Message);
        Assert.AreEqual(BridgeTransactionStatus.Pending, withdrawn.Result.Status);
    }

    [TestMethod]
    public async Task ASubmitWithoutAClearAnswerIsNeverReportedAsCanceled()
    {
        using var gateway = Gateway("the connection dropped");
        using var provider = Provider(gateway);
        var withdrawn = await provider.WithdrawAsync(1m, Address(OwnerKey), OwnerKey);
        Assert.IsTrue(withdrawn.IsError);
        Assert.IsFalse(withdrawn.Result.IsSuccessful);
        Assert.AreEqual(BridgeTransactionStatus.Pending, withdrawn.Result.Status);
        StringAssert.StartsWith(withdrawn.Result.TransactionId, "txid_");
        StringAssert.Contains(withdrawn.Message, withdrawn.Result.TransactionId);

        var sent = await provider.SendTokenAsync(Send(OwnerKey));
        Assert.IsTrue(sent.IsError);
        StringAssert.Contains(sent.Message, "txid_");
    }

    [TestMethod]
    [DataRow("CommittedSuccess", BridgeTransactionStatus.Completed)]
    [DataRow("CommittedFailure", BridgeTransactionStatus.Canceled)]
    [DataRow("PermanentlyRejected", BridgeTransactionStatus.Canceled)]
    [DataRow("LikelyButNotCertainRejection", BridgeTransactionStatus.Pending)]
    [DataRow("CommitPendingOutcomeUnknown", BridgeTransactionStatus.Pending)]
    [DataRow("Pending", BridgeTransactionStatus.Pending)]
    [DataRow("Unknown", BridgeTransactionStatus.NotFound)]
    public async Task OnlyACertainOutcomeIsReportedAsFinal(string intentStatus, BridgeTransactionStatus expected)
    {
        using var gateway = new RecordingEndpoint((_, _) => $"{{\"intent_status\":\"{intentStatus}\"}}");
        using var provider = Provider(gateway);
        var status = await provider.GetTransactionStatusAsync("txid_tdx_2_1example");
        Assert.IsFalse(status.IsError, status.Message);
        Assert.AreEqual(expected, status.Result);
    }

    [TestMethod]
    public async Task ATokenOrOperationTheProviderCannotSignIsRefused()
    {
        using var gateway = Gateway();
        using var provider = Provider(gateway);
        var outcomes = (await UnsupportedTransferChecks.TokenCalls(provider)).Where(outcome => !outcome.Operation.StartsWith("SendToken", StringComparison.Ordinal)).ToList();
        outcomes.Add(UnsupportedTransferChecks.Read("SendToken of another token", await provider.SendTokenAsync(Send(OwnerKey, "resource_tdx_2_1another"))));
        outcomes.Add(UnsupportedTransferChecks.Read("SendTransaction", await provider.SendTransactionAsync(Address(OwnerKey), Address(OtherKey), 1m, "memo")));
        Assert.AreEqual("", UnsupportedTransferChecks.Problems("Radix", outcomes, gateway.Requests.Count));
    }
}
