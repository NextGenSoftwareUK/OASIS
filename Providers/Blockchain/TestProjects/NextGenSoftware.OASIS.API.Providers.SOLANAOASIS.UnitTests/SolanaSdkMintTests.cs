using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Repositories;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana;
using Solnet.Rpc;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.UnitTests;

[TestClass]
public class SolanaSdkMintTests
{
    [DataTestMethod][DataRow(-1,500)][DataRow(0,0)][DataRow(13,1300)][DataRow(100,10000)]
    public async Task RequestedRoyaltyIsEncodedInActualSdkMetadata(int percentage,int expectedBasisPoints)
    {
        const string uri="https://example.invalid/royalty-proof-unique.json";
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;proxy.Scenario="finalized";
        var result=await new SolanaService(owner,rpc).MintNftAsync(new MintWeb3NFTRequest
            {Title="royalty fixture",Symbol="OWN",JSONMetaDataURL=uri,RoyaltyPercentage=percentage<0?null:percentage});
        Assert.IsFalse(result.IsError,result.Message);Assert.AreEqual(1,proxy.Sends);
        var tx=Solnet.Rpc.Models.Transaction.Deserialize(proxy.SignedTransactions.Single());
        var uriBytes=System.Text.Encoding.UTF8.GetBytes(uri);
        var metadata=tx.Instructions.Where(instruction=>instruction.ProgramId.SequenceEqual(Solnet.Metaplex.NFT.Library.MetadataProgram.ProgramIdKey.KeyBytes))
            .Select(instruction=>instruction.Data).Single(bytes=>FindUri(bytes,uriBytes)>=0);
        var offset=FindUri(metadata,uriBytes)+uriBytes.Length;
        Assert.IsTrue(offset+2<=metadata.Length);
        // Canonical Token Metadata DataV2 Borsh layout: URI string, then u16 seller_fee_basis_points.
        Assert.AreEqual(expectedBasisPoints,metadata[offset]|metadata[offset+1]<<8);
    }

    private static int FindUri(byte[] bytes,byte[] uri)
    {
        for(var index=0;index<=bytes.Length-uri.Length;index++)if(bytes.AsSpan(index,uri.Length).SequenceEqual(uri))return index;
        return -1;
    }

    [DataTestMethod][DataRow(-1)][DataRow(101)]
    public async Task OutOfRangeRoyaltyCannotBroadcast(int percentage)
    {
        var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;proxy.Scenario="finalized";
        var result=await new SolanaService(new Account(),rpc).MintNftAsync(new MintWeb3NFTRequest
            {Title="invalid royalty",Symbol="OWN",JSONMetaDataURL="https://example.invalid/invalid.json",RoyaltyPercentage=percentage});
        Assert.IsTrue(result.IsError);Assert.IsInstanceOfType(result.Exception,typeof(ArgumentOutOfRangeException));Assert.AreEqual(0,proxy.Sends);
    }

    [DataTestMethod][DataRow(false)][DataRow(true)]
    public async Task PublicMintKeepsCollectionVerificationWarningAndFinalizedMint(bool synchronous)
    {
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;
        proxy.Scenario="finalized";proxy.FailFollowupSimulation=true;
        var provider=new SolanaOASIS("http://127.0.0.1:1",owner.PrivateKey.Key,owner.PublicKey.Key);
        typeof(SolanaOASIS).GetField("_solanaService",BindingFlags.NonPublic|BindingFlags.Instance)!
            .SetValue(provider,new SolanaService(owner,rpc));
        var request=new MintWeb3NFTRequest{Title="warning fixture",Symbol="OWN",JSONMetaDataURL="https://example.invalid/owned.json",
            CollectionPublicKey=new Account().PublicKey.Key,WaitTillNFTVerified=false};
        var result=synchronous?provider.MintNFT(request):await provider.MintNFTAsync(request);
        Assert.IsFalse(result.IsError,result.Message);Assert.IsTrue(result.IsWarning);Assert.IsTrue(result.WarningCount>0);
        Assert.IsTrue(result.IsSaved);Assert.AreEqual(1,proxy.Sends);Assert.AreEqual(proxy.Signature,result.Result.TransactionResult);
        StringAssert.Contains(result.Message,"collection verification failed");
    }

    [DataTestMethod][DataRow(false,false)][DataRow(true,false)][DataRow(false,true)][DataRow(true,true)]
    public async Task PublicMintAcceptsIndependentInterfaceAndPreservesOriginalOutcome(bool synchronous,bool lost)
    {
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;
        proxy.Scenario=lost?"lost-reply":"finalized";
        var provider=new SolanaOASIS("http://127.0.0.1:1",owner.PrivateKey.Key,owner.PublicKey.Key);
        typeof(SolanaOASIS).GetField("_solanaService",BindingFlags.NonPublic|BindingFlags.Instance)!
            .SetValue(provider,new SolanaService(owner,rpc));
        var request=DispatchProxy.Create<NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.IMintWeb3NFTRequest,IndependentMintRequest>();
        request.Title="interface NFT";request.Symbol="OWN";request.JSONMetaDataURL="https://example.invalid/owned.json";
        var result=synchronous?provider.MintNFT(request):await provider.MintNFTAsync(request);
        Assert.AreEqual(lost,result.IsError,result.Exception?.ToString()??result.Message);Assert.AreEqual(1,proxy.Sends);
        if(lost){Assert.IsFalse(result.IsSaved);Assert.IsInstanceOfType(result.Exception,typeof(SolanaTransactionReconciliationException));
            Assert.AreEqual(proxy.Signature,((SolanaTransactionReconciliationException)result.Exception).OriginalTransactionId);}
        else{Assert.IsTrue(result.IsSaved);Assert.AreEqual(proxy.Signature,result.Result.TransactionResult);
            Assert.AreEqual("OWN",result.Result.Web3NFT.Symbol);Assert.IsFalse(string.IsNullOrWhiteSpace(result.Result.Web3NFT.NFTTokenAddress));}
    }

    public class IndependentMintRequest:DispatchProxy
    {
        private readonly Dictionary<string,object?> _values=new();
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            if(method!.Name.StartsWith("set_",StringComparison.Ordinal)){_values[method.Name[4..]]=args![0];return null;}
            if(method.Name.StartsWith("get_",StringComparison.Ordinal))return _values.TryGetValue(method.Name[4..],out var value)?value:
                method.ReturnType.IsValueType?Activator.CreateInstance(method.ReturnType):null;
            throw new NotSupportedException("Property-only independent request fixture.");
        }
    }

    [DataTestMethod][DataRow(false)][DataRow(true)][DoNotParallelize]
    public async Task AwaitingSdkMintMustNotReplaceProcessConsoleWriter(bool collection)
    {
        var original=Console.Out;var rpc=DispatchProxy.Create<IRpcClient,HeldBroadcastProxy>();
        var proxy=(HeldBroadcastProxy)(object)rpc;proxy.Scenario="finalized";
        var service=new SolanaService(new Account(),rpc);
        Task operation=collection?service.CreateCollectionNftAsync("owned","OWN","https://example.invalid/collection.json")
            :service.MintNftAsync(new MintWeb3NFTRequest{Title="owned",Symbol="OWN",JSONMetaDataURL="https://example.invalid/nft.json"});
        var stable=false;
        try {await proxy.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));stable=ReferenceEquals(original,Console.Out);}
        finally {
            proxy.Reply.TrySetException(new IOException("owned held SDK response"));
            await operation.WaitAsync(TimeSpan.FromSeconds(10));
            if(!ReferenceEquals(original,Console.Out))Console.SetOut(original); // Test isolation only.
        }
        Assert.IsTrue(stable,"An awaited SDK operation replaced the process-wide Console.Out writer.");
    }

    public class HeldBroadcastProxy:MintProxy
    {
        public int Broadcasts;
        public readonly TaskCompletionSource<bool> Entered=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<Solnet.Rpc.Core.Http.RequestResult<string>> Reply=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            if(method!.Name=="SendTransactionAsync"){
                var count=Interlocked.Increment(ref Broadcasts);Entered.TrySetResult(true);
                if(count==1)return Reply.Task;
            }
            return base.Invoke(method,args);
        }
    }
    [TestMethod]
    public async Task QueuedSdkSubmissionFreezesBytesAndResumesAfterFinalizedPredecessor()
    {
        var rpc=DispatchProxy.Create<IRpcClient,HeldBroadcastProxy>();var proxy=(HeldBroadcastProxy)(object)rpc;proxy.Scenario="finalized";
        var wrapped=((IRpcClient Client,FinalizedSolanaRpc State))typeof(FinalizedSolanaRpc).GetMethod("Wrap",BindingFlags.NonPublic|BindingFlags.Static)!
            .Invoke(null,new object[]{rpc,new Account()})!;
        var firstBytes=new byte[70];firstBytes[0]=1;firstBytes[1]=31;
        var secondBytes=(byte[])firstBytes.Clone();secondBytes[1]=32;
        var first=wrapped.Client.SendTransactionAsync(firstBytes);await proxy.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second=wrapped.Client.SendTransactionAsync(secondBytes);secondBytes[1]=99;
        Assert.AreEqual(1,proxy.Broadcasts);
        var signature=Solnet.Wallet.Utilities.Encoders.Base58.EncodeData(firstBytes.AsSpan(1,64).ToArray());
        using var response=new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        proxy.Reply.SetResult(new Solnet.Rpc.Core.Http.RequestResult<string>(response,signature){WasRequestSuccessfullyHandled=true});
        await Task.WhenAll(first,second);
        Assert.AreEqual(2,proxy.Broadcasts);Assert.AreEqual((byte)32,proxy.Signed![1]);
        Assert.AreEqual(2,wrapped.State.FinalizedSignatures.Count);Assert.IsNull(wrapped.State.SubmissionFailure);
    }
    [DataTestMethod][DataRow(false)][DataRow(true)]
    public async Task ConcurrentSdkSubmissionsCannotBypassUnknownOutcomeFence(bool encoded)
    {
        var rpc=DispatchProxy.Create<IRpcClient,HeldBroadcastProxy>();var proxy=(HeldBroadcastProxy)(object)rpc;proxy.Scenario="finalized";
        var wrapped=((IRpcClient Client,FinalizedSolanaRpc State))typeof(FinalizedSolanaRpc).GetMethod("Wrap",BindingFlags.NonPublic|BindingFlags.Static)!
            .Invoke(null,new object[]{rpc,new Account()})!;
        var bytes=new byte[70];bytes[0]=1;bytes[1]=31;
        Task<Solnet.Rpc.Core.Http.RequestResult<string>> Send()=>encoded?wrapped.Client.SendTransactionAsync(Convert.ToBase64String(bytes)):wrapped.Client.SendTransactionAsync(bytes);
        var first=Send();await proxy.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second=Send();proxy.Reply.SetException(new IOException("owned held broadcast response loss"));
        var firstFailure=await Assert.ThrowsExceptionAsync<SolanaTransactionReconciliationException>(()=>first);
        var secondFailure=await Assert.ThrowsExceptionAsync<SolanaTransactionReconciliationException>(()=>second);
        Assert.AreEqual(1,proxy.Broadcasts);Assert.AreSame(firstFailure,secondFailure);
        Assert.AreSame(firstFailure,wrapped.State.SubmissionFailure);Assert.AreEqual(0,wrapped.State.FinalizedSignatures.Count);
    }
    [DataTestMethod]
    [DataRow(false)] [DataRow(true)]
    public async Task ActualMetaplexSdkMintUsesFinalizedSubmissionAndKeepsLostReplyIdentity(bool lost)
    {
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;
        proxy.Scenario=lost ? "lost-reply":"finalized";
        var result=await new SolanaService(owner,rpc).MintNftAsync(new MintWeb3NFTRequest
        {Title="SDK boundary NFT",Symbol="OASIS",JSONMetaDataURL="https://example.invalid/nft.json",FreezeMetadata=false});
        Assert.AreEqual(lost,result.IsError,result.Exception?.ToString() ?? result.Message);
        Assert.AreEqual(1,proxy.Sends);Assert.AreEqual(lost ? 0:1,proxy.StatusReads);
        if(lost)
        {
            Assert.IsNull(result.Result);Assert.IsInstanceOfType(result.Exception,typeof(SolanaTransactionReconciliationException));
            Assert.AreEqual(proxy.Signature,((SolanaTransactionReconciliationException)result.Exception).OriginalTransactionId);
            Assert.AreSame(proxy.LostReply,result.Exception.InnerException);
        }
        else {Assert.IsTrue(result.IsSaved);Assert.AreEqual(proxy.Signature,result.Result.TransactionHash);}
        Assert.AreEqual((byte)2,proxy.Signed![0]);
        Assert.IsTrue(owner.Verify(proxy.Signed.AsSpan(129).ToArray(),proxy.Signed.AsSpan(1,64).ToArray()));
    }

    [DataTestMethod]
    [DataRow(-32002,"Transaction simulation failed: Attempt to debit an account but found no record of a prior credit.",true)]
    [DataRow(-32002,"Transaction simulation failed: This transaction has already been processed",false)]
    [DataRow(-32005,"Node is unhealthy",false)]
    public async Task OnlyAPreflightRefusalFromTheNodeSaysNothingWasSent(int code,string reason,bool nothingSent)
    {
        var rpc=DispatchProxy.Create<IRpcClient,RefusingProxy>();var proxy=(RefusingProxy)(object)rpc;
        proxy.Scenario="finalized";proxy.Code=code;proxy.Reason=reason;
        var result=await new SolanaService(new Account(),rpc).MintNftAsync(new MintWeb3NFTRequest
            {Title="refused",Symbol="OWN",JSONMetaDataURL="https://example.invalid/refused.json"});
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(nothingSent,
            result.ErrorCode==NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintErrorCodes.NothingSent,result.Message);
    }

    /// <summary>A node that answers a send with an error.</summary>
    public class RefusingProxy:MintProxy
    {
        public int Code;public string Reason="";
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            if(method!.Name!="SendTransactionAsync")return base.Invoke(method,args);
            var response=new Solnet.Rpc.Core.Http.RequestResult<string>(new HttpResponseMessage(System.Net.HttpStatusCode.OK),null)
                {WasRequestSuccessfullyHandled=false,ServerErrorCode=Code,Reason=Reason};
            return Task.FromResult(response);
        }
    }

    [TestMethod]
    public async Task AMintThatFailsBeforeSendingSaysNothingWasSent()
    {
        var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;proxy.Scenario="finalized";
        var rejected=await new SolanaService(new Account(),rpc).MintNftAsync(new MintWeb3NFTRequest
            {Title="bad royalty",Symbol="OWN",JSONMetaDataURL="https://example.invalid/bad.json",RoyaltyPercentage=101});
        Assert.AreEqual(NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintErrorCodes.NothingSent,rejected.ErrorCode);

        proxy.Scenario="lost-reply";
        var unknown=await new SolanaService(new Account(),rpc).MintNftAsync(new MintWeb3NFTRequest
            {Title="lost",Symbol="OWN",JSONMetaDataURL="https://example.invalid/lost.json"});
        Assert.IsTrue(unknown.IsError);
        Assert.AreNotEqual(NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintErrorCodes.NothingSent,unknown.ErrorCode);
    }

    [TestMethod]
    public async Task ActualSdkMintWaitsForFinalizedStatusWithoutSecondBroadcast()
    {
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;proxy.Scenario="pending";
        var result=await new SolanaService(owner,rpc).MintNftAsync(new MintWeb3NFTRequest {Title="NFT",Symbol="NFT",JSONMetaDataURL="https://example.invalid/nft.json"});
        Assert.IsFalse(result.IsError,result.Exception?.ToString());Assert.AreEqual(1,proxy.Sends);Assert.AreEqual(2,proxy.StatusReads);
    }

    [TestMethod]
    public async Task PostMintUnknownVerificationKeepsConfirmedMintAndPendingVerificationIdentities()
    {
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;proxy.FailVerification=true;proxy.Scenario="finalized";
        var result=await new SolanaService(owner,rpc).MintNftAsync(new MintWeb3NFTRequest {Title="NFT",Symbol="NFT",JSONMetaDataURL="https://example.invalid/nft.json",
            CollectionPublicKey=new Account().PublicKey.Key,WaitTillNFTVerified=true});
        Assert.IsTrue(result.IsError);Assert.IsNull(result.Result);Assert.AreEqual(2,proxy.Sends);
        var partial=(SolanaPartialMutationException)result.Exception;
        Assert.AreEqual(proxy.Submitted[0],partial.CommittedSignatures.Single());
        var pending=(SolanaTransactionReconciliationException)partial.InnerException!;
        Assert.AreEqual(proxy.Submitted[1],pending.OriginalTransactionId);Assert.AreSame(proxy.LostReply,pending.InnerException);
    }

    [DataTestMethod]
    [DataRow(false)] [DataRow(true)]
    public async Task SdkSubmissionWrapperRefusesReplayAfterUnknownOutcome(bool encoded)
    {
        var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;proxy.Scenario="lost-reply";
        var wrapped=((IRpcClient Client,FinalizedSolanaRpc State))typeof(FinalizedSolanaRpc).GetMethod("Wrap",BindingFlags.NonPublic|BindingFlags.Static)!
            .Invoke(null,new object[] {rpc,new Account()})!;
        var bytes=new byte[70];bytes[0]=1;bytes[1]=31;
        Task<Solnet.Rpc.Core.Http.RequestResult<string>> Send() => encoded ? wrapped.Client.SendTransactionAsync(Convert.ToBase64String(bytes)):wrapped.Client.SendTransactionAsync(bytes);
        var first=await Assert.ThrowsExceptionAsync<SolanaTransactionReconciliationException>(Send);
        var second=await Assert.ThrowsExceptionAsync<SolanaTransactionReconciliationException>(Send);
        Assert.AreSame(first,second);Assert.AreSame(first,wrapped.State.SubmissionFailure);Assert.AreEqual(1,proxy.Sends);Assert.AreEqual(0,wrapped.State.FinalizedSignatures.Count);
    }

    [DataTestMethod]
    [DataRow("valid")] [DataRow("mint-unknown")] [DataRow("size-unknown")] [DataRow("size-preflight")]
    public async Task ActualSdkCollectionCreationRetainsBothFinalizedOrPartialNativeOutcomes(string scenario)
    {
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;
        proxy.Scenario=scenario=="mint-unknown" ? "lost-reply":"finalized";
        proxy.FailVerification=scenario=="size-unknown";proxy.FailFollowupSimulation=scenario=="size-preflight";
        var result=await new SolanaService(owner,rpc).CreateCollectionNftAsync("SDK collection","OASIS","https://example.invalid/collection.json",19);
        Assert.AreEqual(scenario!="valid",result.IsError,result.Exception?.ToString());
        if(scenario=="valid")
        {
            Assert.IsTrue(result.IsSaved);Assert.AreEqual(2,proxy.Sends);Assert.AreEqual(2,proxy.StatusReads);
            Assert.AreEqual(proxy.Submitted[0],result.Result.TransactionHash);Assert.AreEqual(proxy.Submitted[1],result.Result.SetCollectionSizeTransactionHash);
        }
        else
        {
            Assert.IsNull(result.Result);Assert.IsFalse(result.IsSaved);
            if(scenario=="mint-unknown")
            {
                Assert.AreEqual(1,proxy.Sends);Assert.AreEqual(proxy.Submitted[0],((SolanaTransactionReconciliationException)result.Exception).OriginalTransactionId);
            }
            else
            {
                var partial=(SolanaPartialMutationException)result.Exception;
                Assert.AreEqual(proxy.Submitted[0],partial.CommittedSignatures.Single());
                if(scenario=="size-unknown")
                {
                    Assert.AreEqual(2,proxy.Sends);
                    Assert.AreEqual(proxy.Submitted[1],((SolanaTransactionReconciliationException)partial.InnerException!).OriginalTransactionId);
                }
                else {Assert.AreEqual(1,proxy.Sends);Assert.IsInstanceOfType(partial.InnerException,typeof(InvalidOperationException));}
            }
        }
    }

    [TestMethod]
    public async Task FreezeAtCreationIsEncodedBySdkWithoutSecondMutation()
    {
        var owner=new Account();var metadata=new List<byte[]>();
        foreach(var freeze in new[] {false,true})
        {
            var rpc=DispatchProxy.Create<IRpcClient,MintProxy>();var proxy=(MintProxy)(object)rpc;proxy.Scenario="finalized";
            var result=await new SolanaService(owner,rpc).MintNftAsync(new MintWeb3NFTRequest
            {Title="freeze fixture",Symbol="OASIS",JSONMetaDataURL="https://example.invalid/nft.json",FreezeMetadata=freeze});
            Assert.IsFalse(result.IsError,result.Exception?.ToString());Assert.AreEqual(1,proxy.Sends,"Freeze must be encoded at creation, not a second mutation.");
            var tx=Solnet.Rpc.Models.Transaction.Deserialize(proxy.SignedTransactions.Single());
            metadata.Add(tx.Instructions.Where(instruction=>instruction.ProgramId.SequenceEqual(Solnet.Metaplex.NFT.Library.MetadataProgram.ProgramIdKey.KeyBytes))
                .SelectMany(instruction=>instruction.Data).ToArray());
        }
        Assert.AreEqual(metadata[0].Length,metadata[1].Length);Assert.IsTrue(metadata[0].Length>0);
        var differences=Enumerable.Range(0,metadata[0].Length).Where(index=>metadata[0][index]!=metadata[1][index]).ToArray();
        Assert.AreEqual(1,differences.Length);Assert.AreEqual((byte)1,metadata[0][differences[0]]);Assert.AreEqual((byte)0,metadata[1][differences[0]]);
    }

    [DataTestMethod][DataRow("landed")][DataRow("expired")][DataRow("concurrent")][DataRow("altered")][DataRow("other-signature")][DataRow("other-payer")]
    public async Task ARetriedNormalMintChecksTheRecordedTransactionBeforeSigningAnother(string scenario)
    {
        var owner=new Account();var rpc=DispatchProxy.Create<IRpcClient,RetryProxy>();var proxy=(RetryProxy)(object)rpc;proxy.Scenario="lost-reply";
        var journal=new MemoryJournal();var service=new SolanaService(owner,rpc);
        MintWeb3NFTRequest Request()=>new(){Title="NFT",Symbol="NFT",JSONMetaDataURL="https://example.invalid/nft.json",MintJournal=journal};

        if(scenario=="concurrent")
        {
            journal.Refuse=true;                              // another request recorded this mint first
            var refused=await service.MintNftAsync(Request());
            Assert.IsTrue(refused.IsError);Assert.AreEqual(0,proxy.Sends,"nothing may be sent without its record");
            return;
        }

        var first=await service.MintNftAsync(Request());      // accepted, but the reply is lost
        Assert.IsTrue(first.IsError);Assert.AreEqual(1,proxy.Sends);
        var recorded=journal.Attempt!;
        Assert.AreEqual(proxy.Signature,recorded.Signature);

        proxy.Retrying=true;proxy.Scenario="finalized";proxy.Landed=scenario!="expired";
        if(scenario=="other-signature")
        {
            recorded.Signature=Solnet.Wallet.Utilities.Encoders.Base58.EncodeData(Enumerable.Repeat((byte)7,64).ToArray());
            var other=await service.MintNftAsync(Request());
            Assert.IsTrue(other.IsError);Assert.IsNull(other.Result);Assert.AreEqual(1,proxy.Sends);
            return;
        }
        if(scenario=="other-payer")
        {
            // The same record read by a server with another wallet: it did not pay for this transaction.
            var other=await new SolanaService(new Account(),rpc).MintNftAsync(Request());
            Assert.IsTrue(other.IsError);Assert.IsNull(other.Result);Assert.AreEqual(1,proxy.Sends);
            return;
        }
        if(scenario=="altered")
        {
            // The recorded signature over a body naming another mint: the second account key follows the fee payer.
            var bytes=Convert.FromBase64String(recorded.SignedTransactionBase64);
            bytes[1+64*bytes[0]+3+1+32]^=1;
            recorded.SignedTransactionBase64=Convert.ToBase64String(bytes);
            var altered=await service.MintNftAsync(Request());
            Assert.IsTrue(altered.IsError);Assert.IsNull(altered.Result);Assert.AreEqual(1,proxy.Sends,"nothing may be minted or delivered");
            return;
        }
        var retry=await service.MintNftAsync(Request());

        if(scenario=="landed")
        {
            Assert.IsFalse(retry.IsError,retry.Message);Assert.AreEqual(1,proxy.Sends,"the retry must not mint");
            Assert.AreEqual(recorded.Signature,retry.Result.TransactionHash);
            Assert.IsFalse(string.IsNullOrWhiteSpace(retry.Result.MintAccount));
        }
        else
        {
            Assert.AreEqual(2,proxy.Sends,"an expired transaction that never landed is signed again");
            Assert.AreNotSame(recorded,journal.Attempt);
        }
    }

    private sealed class MemoryJournal:NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.INftMintJournal
    {
        public NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintAttempt? Attempt;
        public bool Refuse;
        public NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintAttempt PriorAttempt=>Attempt!;
        public Task<NextGenSoftware.OASIS.Common.OASISResult<bool>> RecordSignedAsync(NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintAttempt attempt)
        {
            if(!Refuse)Attempt=attempt;
            return Task.FromResult(new NextGenSoftware.OASIS.Common.OASISResult<bool>(!Refuse){IsError=Refuse});
        }
    }

    /// <summary>After <see cref="Retrying"/> it answers for the recorded transaction: finalized, or long expired and unseen.</summary>
    public class RetryProxy:MintProxy
    {
        public bool Retrying,Landed;private bool _resigned;
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            if(method!.Name=="SendTransactionAsync" && Retrying)_resigned=true;
            var json=method.Name switch
            {
                "GetEpochInfoAsync"=>"{\"absoluteSlot\":100,\"blockHeight\":1000}",
                "GetSignatureStatusesAsync" when Retrying && !_resigned=>Landed
                    ?"{\"context\":{\"slot\":100},\"value\":[{\"slot\":99,\"err\":null,\"confirmationStatus\":\"finalized\"}]}"
                    :"{\"context\":{\"slot\":100},\"value\":[null]}",
                _=>null
            };
            if(json==null)return base.Invoke(method,args);
            var resultType=method.ReturnType.GetGenericArguments()[0];var valueType=resultType.GetGenericArguments()[0];
            var response=Activator.CreateInstance(resultType,new HttpResponseMessage(System.Net.HttpStatusCode.OK),JsonConvert.DeserializeObject(json,valueType));
            resultType.GetProperty("WasRequestSuccessfullyHandled")!.SetValue(response,true);
            return typeof(Task).GetMethod("FromResult")!.MakeGenericMethod(resultType).Invoke(null,new[] {response});
        }
    }

    public class MintProxy:SolanaCollectionSizeTests.CollectionProxy
    {
        public bool FailVerification,FailFollowupSimulation;public List<string> Submitted=new();
        public List<byte[]> SignedTransactions=new();
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            string? json=method!.Name switch
            {
                "GetMinimumBalanceForRentExemptionAsync"=>"1000000",
                "GetBalanceAsync"=>"{\"value\":100000000000}",
                "GetAccountInfoAsync"=>"{\"value\":null}",_=>null
            };
            if(json==null)
            {
                if(method.Name=="SendTransactionAsync" && FailVerification && Sends==1) Scenario="lost-reply";
                if(method.Name=="SimulateTransactionAsync" && FailFollowupSimulation && Sends==1) Scenario="simulation-failure";
                var before=Sends;
                try {return base.Invoke(method,args);}
                finally {if(Sends>before){Submitted.Add(Signature);SignedTransactions.Add((byte[])Signed!.Clone());}}
            }
            var resultType=method.ReturnType.GetGenericArguments()[0];var valueType=resultType.GetGenericArguments()[0];
            var response=Activator.CreateInstance(resultType,new HttpResponseMessage(System.Net.HttpStatusCode.OK),JsonConvert.DeserializeObject(json,valueType));
            resultType.GetProperty("WasRequestSuccessfullyHandled")!.SetValue(response,true);
            return typeof(Task).GetMethod("FromResult")!.MakeGenericMethod(resultType).Invoke(null,new[] {response});
        }
    }
}
