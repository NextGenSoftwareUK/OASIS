using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Solnet.Wallet;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.IntegrationTests;

[TestClass]
public sealed class SolanaVersionedFeeReadAcceptance
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod][TestCategory("NativeFeeLocalValidator")]
    public async Task UnobservedSignatureUsesSuccessfulNativeHistoryLookupWithoutSubmission()
    {
        var endpoint=Environment.GetEnvironmentVariable("OASIS_SOLANA_READONLY_RPC_URL")??"http://127.0.0.1:8899";
        var account=new Account();
        var provider=new SolanaOASIS(endpoint,account.PrivateKey.Key,account.PublicKey.Key);
        var signature=Solnet.Wallet.Utilities.Encoders.Base58.EncodeData(new byte[64]);
        using var cancellation=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var result=await provider.GetTransactionStatusAsync(signature,cancellation.Token);
        Assert.IsFalse(result.IsError,result.Exception?.ToString());Assert.IsTrue(result.IsLoaded);
        Assert.AreEqual(BridgeTransactionStatus.NotFound,result.Result);
        TestContext.WriteLine("Read-only original lookup returned no finalized transaction and no native history status: "+signature);
    }

    [DataTestMethod][DataRow(0)][DataRow(1)][TestCategory("NativeFeeLocalValidator")]
    public async Task FinalizedVersionedReceiptAndBridgeStatusMatchOriginalMetadata(int transactionVersion)
    {
        var endpoint=Environment.GetEnvironmentVariable("OASIS_SOLANA_READONLY_RPC_URL")
            ?? "http://127.0.0.1:8899";
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(120));
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){BaseAddress=new Uri(endpoint)};
        async Task<JsonElement> Read(string method,object[] parameters)
        {
            using var response=await http.PostAsJsonAsync("",new{jsonrpc="2.0",id=1,method,@params=parameters},timeout.Token);
            Assert.AreEqual(HttpStatusCode.OK,response.StatusCode);
            using var document=JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            var envelope=document.RootElement;
            Assert.IsFalse(envelope.TryGetProperty("error",out _),envelope.ToString());
            Assert.AreEqual(1,envelope.GetProperty("id").GetInt32());
            return envelope.GetProperty("result").Clone();
        }
        var genesis=(await Read("getGenesisHash",Array.Empty<object>())).GetString();
        // Submits its own transaction: a throwaway key, funded by the validator's faucet, on this machine only.
        Assert.IsTrue(http.BaseAddress!.IsLoopback,"This test submits a transaction, so it runs only against a local test validator.");
        var account=new Account();
        async Task Finalized(string submitted)
        {
            while(true){
                var status=(await Read("getSignatureStatuses",new object[]{new[]{submitted}})).GetProperty("value")[0];
                if(status.ValueKind==JsonValueKind.Object && status.GetProperty("confirmationStatus").GetString()=="finalized")return;
                await Task.Delay(500,timeout.Token);
            }
        }
        await Finalized((await Read("requestAirdrop",new object[]{account.PublicKey.Key,1_000_000_000UL})).GetString()!);
        var blockhash=(await Read("getLatestBlockhash",new object[]{new{commitment="finalized"}}))
            .GetProperty("value").GetProperty("blockhash").GetString()!;
        var wire=SelfTransfer(transactionVersion,account,Solnet.Wallet.Utilities.Encoders.Base58.DecodeData(blockhash));
        var signature=(await Read("sendTransaction",new object[]{Convert.ToBase64String(wire),new{encoding="base64"}})).GetString();
        await Finalized(signature!);
        var native=await Read("getTransaction",new object[]{signature!,new{
            commitment="finalized",encoding="json",maxSupportedTransactionVersion=1}});
        Assert.AreEqual(transactionVersion,native.GetProperty("version").GetInt32());
        var provider=new SolanaOASIS(endpoint,account.PrivateKey.Key,account.PublicKey.Key);
        var observed=await provider.GetNativeFeeReceiptAsync(signature!,timeout.Token);
        Assert.IsFalse(observed.IsError,observed.Exception?.ToString());Assert.IsTrue(observed.IsLoaded);
        var receipt=observed.Result;
        Assert.AreEqual(genesis,receipt.GetProperty("chainIdentifier").GetString());
        Assert.AreEqual(signature,receipt.GetProperty("transactionHash").GetString());
        Assert.AreEqual(native.GetProperty("slot").GetUInt64().ToString(),receipt.GetProperty("slot").GetString());
        Assert.AreEqual(native.GetProperty("meta").GetProperty("fee").GetUInt64().ToString(),receipt.GetProperty("netUnits").GetString());
        Assert.AreEqual(native.GetProperty("meta").GetProperty("err").ValueKind==JsonValueKind.Null,receipt.GetProperty("success").GetBoolean());
        Assert.AreEqual(native.GetProperty("transaction").GetProperty("message").GetProperty("accountKeys")[0].GetString(),receipt.GetProperty("payer").GetString());
        var bridge=await provider.GetTransactionStatusAsync(signature!,timeout.Token);
        Assert.IsFalse(bridge.IsError,bridge.Exception?.ToString());Assert.IsTrue(bridge.IsLoaded);
        Assert.AreEqual(native.GetProperty("meta").GetProperty("err").ValueKind==JsonValueKind.Null
            ?BridgeTransactionStatus.Completed:BridgeTransactionStatus.Canceled,bridge.Result);
        TestContext.WriteLine($"Local-validator v{transactionVersion} fee and finalized bridge evidence: "+receipt.GetRawText());
    }

    /// <summary>A one-lamport transfer from the payer to itself in the v0 or v1 (SIMD-0385) wire format.</summary>
    private static byte[] SelfTransfer(int version,Account payer,byte[] blockhash)
    {
        byte[] data={2,0,0,0,1,0,0,0,0,0,0,0}; // System program Transfer, 1 lamport
        var message=new MemoryStream();
        void Write(params byte[] bytes)=>message.Write(bytes);
        void Addresses(){Write(payer.PublicKey.KeyBytes);Write(new byte[32]);} // payer, System program
        if(version==0){
            Write(0x80,1,0,1,2);Addresses();Write(blockhash);
            Write(1,1,2,0,0,(byte)data.Length);Write(data);Write(0); // no address lookup tables
        }else{
            // Config mask: compute-unit limit (bit 2) and loaded-accounts data size (bit 3); both default to zero in v1.
            Write(0x81,1,0,1,12,0,0,0);Write(blockhash);Write(1,2);Addresses();
            Write(BitConverter.GetBytes(10_000u));Write(BitConverter.GetBytes(1_048_576u));
            Write(1,2,(byte)data.Length,0);Write(0,0);Write(data);
        }
        var body=message.ToArray();var signed=payer.Sign(body);
        // v0 puts a signature count before the message; v1 puts the signatures after it.
        return version==0 ? new byte[]{1}.Concat(signed).Concat(body).ToArray() : body.Concat(signed).ToArray();
    }
}
