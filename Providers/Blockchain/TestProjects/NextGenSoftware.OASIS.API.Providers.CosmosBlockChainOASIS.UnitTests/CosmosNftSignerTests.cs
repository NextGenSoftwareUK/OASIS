using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;

namespace NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS.UnitTests;

[TestClass,DoNotParallelize]
public class CosmosNftSignerTests
{
    [DataTestMethod][DataRow(false,false)][DataRow(true,false)][DataRow(false,true)][DataRow(true,true)]
    public async Task SendPreservesOriginalWalletIntentAcrossSignerAwait(bool changeSender,bool verifyPublicKey)
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try{
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1","fixture-chain","different-configured-key","fixture-contract");
            var request=new SendWeb3NFTRequest{TokenAddress="fixture-contract#ownership-matching",TokenId="ownership-matching",
                FromWalletAddress="fixture-owner",ToWalletAddress="fixture-recipient",OwnerPrivateKey="test-only-explicit",OwnerPublicKey=verifyPublicKey?"fixture-public":null!,Amount=1};
            var pending=provider.SendNFTAsync(request);Assert.IsFalse(pending.IsCompleted,"Exercise the asynchronous signer boundary.");
            if(changeSender)request.FromWalletAddress="changed-sender";else request.ToWalletAddress="changed-recipient";
            request.TokenAddress="other-contract#other-token";request.TokenId="other-token";
            var result=await pending;Assert.IsFalse(result.IsError,result.Message);
            Assert.AreEqual(new string('a',64),result.Result.SendNFTTransactionResult);
            Assert.AreEqual("fixture-recipient",result.Result.Web3NFT.SendToAddressAfterMinting);
            Assert.AreEqual("fixture-contract#ownership-matching",result.Result.Web3NFT.NFTTokenAddress);
        }finally{Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }

    [TestMethod]
    public async Task PublicRawBalancePreservesFullRangeAndDecimalQueryErrorsThroughProcess()
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures/nft-signer.mjs"));
        try{
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1",contractAddress:"fixture-contract");
            var raw=await provider.GetCustomTokenBalanceUnitsAsync("balance-max","fixture-owner");
            Assert.IsFalse(raw.IsError,raw.Message);Assert.AreEqual("340282366920938463463374607431768211455",raw.Result);
            var maximum=await provider.GetCustomTokenBalanceAsync("balance-max","fixture-owner");
            Assert.IsTrue(maximum.IsError);Assert.IsInstanceOfType<OverflowException>(maximum.Exception);
            var rounded=await provider.GetCustomTokenBalanceAsync("balance-rounded","fixture-owner");
            Assert.IsTrue(rounded.IsError);StringAssert.Contains(rounded.Message,"represented exactly");
            var invalid=await provider.GetCustomTokenBalanceUnitsAsync("balance-invalid","fixture-owner");
            Assert.IsTrue(invalid.IsError);Assert.IsInstanceOfType<InvalidOperationException>(invalid.Exception);
            var error=await provider.GetCustomTokenBalanceAsync("balance-error","fixture-owner");
            Assert.IsTrue(error.IsError);Assert.IsInstanceOfType<InvalidOperationException>(error.Exception);
            StringAssert.Contains(error.Message,"controlled original balance query rejection");
        }finally{Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }
    [TestMethod]
    public async Task MissingPersistedEncryptionKeyFailsBeforeStorageActivation()
    {
        using var provider=new CosmosBlockChainOASIS(storageEncryptionKeyResolver:()=>null!);
        var result=await provider.ActivateProviderAsync();
        Assert.IsTrue(result.IsError);Assert.IsFalse(provider.IsProviderActivated);
        StringAssert.Contains(result.Message,"separately persisted");
    }

    [TestMethod]
    public async Task OffChainOnlyMetadataCannotBeSilentlyPublished()
    {
        using var provider=new CosmosBlockChainOASIS();
        var result=await provider.MintNFTAsync(new MintWeb3NFTRequest { StoreNFTMetaDataOnChain=false });
        Assert.IsTrue(result.IsError);Assert.IsNull(result.Result);
        Assert.IsInstanceOfType<ArgumentException>(result.Exception);
        StringAssert.Contains(result.Message,"must not be silently published");
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CommittedSendReadbackMustMatchRecipient(bool matching)
    {
        var previous = Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE", Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try
        {
            using var provider = new CosmosBlockChainOASIS("http://127.0.0.1:1","fixture-chain","different-configured-key","fixture-contract");
            var result = await provider.SendNFTAsync(new SendWeb3NFTRequest {
                TokenAddress="fixture-contract#"+(matching?"ownership-matching":"ownership-foreign"),
                FromWalletAddress="fixture-owner",ToWalletAddress="fixture-recipient",OwnerPrivateKey="test-only-explicit",Amount=1 });
            Assert.AreEqual(!matching,result.IsError);
            Assert.AreEqual(new string('a',64),result.Result.SendNFTTransactionResult);
            if (matching) Assert.AreEqual("fixture-recipient",result.Result.Web3NFT.SendToAddressAfterMinting);
            else
            {
                Assert.IsInstanceOfType<CosmosNativeMutationReconciliationException>(result.Exception);
                var evidence=(CosmosNativeMutationReconciliationException)result.Exception;
                Assert.AreEqual(new string('a',64),evidence.OriginalTransactionId);
                Assert.AreEqual(true,evidence.ExecutionSucceeded);
                Assert.IsInstanceOfType<System.IO.InvalidDataException>(evidence.InnerException);
            }
        }
        finally { Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous); }
    }

    [DataTestMethod]
    [DataRow("fixture-chain",false)] [DataRow("foreign-chain",true)] [DataRow("",true)]
    public async Task NativeFeeCapabilityRequiresConfiguredExactChain(string chain,bool rejected)
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try{
            if(chain==""){
                Assert.ThrowsException<ArgumentException>(()=>new CosmosBlockChainOASIS("http://127.0.0.1:1",chain));return;
            }
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1",chain);
            Core.Interfaces.IOASISNativeFeeReceiptProvider capability=provider;
            var result=await capability.GetNativeFeeReceiptAsync(new string('a',64));
            Assert.AreEqual(rejected,result.IsError);Assert.IsFalse(provider.IsProviderActivated);
            if(rejected)Assert.AreEqual(System.Text.Json.JsonValueKind.Undefined,result.Result.ValueKind);
            else{
                Assert.AreEqual(chain,result.Result.GetProperty("chainId").GetString());Assert.IsFalse(result.Result.GetProperty("success").GetBoolean());
                Assert.AreEqual("5",result.Result.GetProperty("fees")[0].GetProperty("amount").GetString());
            }
        }finally{Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }
    [DataTestMethod]
    [DataRow("failed")] [DataRow("executed")] [DataRow("unknown")]
    [DataRow("bad-status")] [DataRow("bad-shape")] [DataRow("missing-status")]
    [DataRow("bad-error")] [DataRow("missing-error")] [DataRow("ordinary")]
    [DataRow("invalid-hash")] [DataRow("unknown-executed")]
    public async Task NativeEvidenceSurvivesSdkBoundaryAndMalformedEvidenceCannotEnableReplay(string mode)
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try
        {
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1","fixture-chain","configured-test-key","fixture-contract");
            var result=await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress="fixture-contract#native-evidence-"+mode,OwnerPrivateKey="test-only-explicit",OwnerPublicKey=null,OwnerSeedPhrase=null });
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
            Assert.AreEqual(mode!="ordinary",Core.Helpers.NativeMutationReconciliation.IsRequired(result.Exception));
            if(mode!="ordinary")
            {
                Assert.IsInstanceOfType<CosmosNativeMutationReconciliationException>(result.Exception);
                var evidence=(CosmosNativeMutationReconciliationException)result.Exception;
                Assert.AreEqual(mode is "unknown" or "bad-shape" or "bad-error" or "missing-error" or "invalid-hash" or "unknown-executed" ? null : new string('a',64),evidence.OriginalTransactionId);
                Assert.AreEqual(mode=="failed" ? (bool?)false : mode=="executed" ? (bool?)true : null,evidence.ExecutionSucceeded);
                if(mode is "bad-status" or "bad-shape" or "missing-status" or "bad-error" or "missing-error") Assert.IsNotNull(evidence.InnerException);
            }
            StringAssert.Contains(result.Message,mode is "bad-error" or "missing-error" ? "Malformed Cosmos native mutation error envelope" : "original controlled native error");
            Assert.IsFalse(result.Message.Contains("test-only-explicit"));
        }
        finally {Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }

    [DataTestMethod]
    [DataRow("a", false)]
    [DataRow("b", true)]
    [DataRow("c", true)]
    public async Task SuppliedNftCustodyProofMustAgreeBeforeRelease(string digestCharacter, bool rejected)
    {
        var previous = Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE", Path.Combine(AppContext.BaseDirectory, "Fixtures", "nft-signer.mjs"));
        try
        {
            using var provider = new CosmosBlockChainOASIS("http://127.0.0.1:1", "fixture-chain", "test-only-explicit", "fixture-contract");
            var result = await provider.DepositNFTAsync("fixture-contract#fixture-token", "fixture-token", "fixture-recipient", new string(digestCharacter[0], 64));
            Assert.AreEqual(rejected, result.IsError, result.Message);
            if (rejected) Assert.IsNull(result.Result);
            else Assert.AreEqual(new string('a',64), result.Result.TransactionId);
        }
        finally { Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE", previous); }
    }

    [DataTestMethod]
    [DataRow(false, null)] [DataRow(false, "fixture-public")] [DataRow(false, "wrong-public")]
    [DataRow(true, null)] [DataRow(true, "fixture-public")] [DataRow(true, "wrong-public")]
    public async Task BurnValidatesPublicKeyWithoutTreatingItAsWalletAddress(bool token, string? publicKey)
    {
        var previous = Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE", Path.Combine(AppContext.BaseDirectory, "Fixtures", "nft-signer.mjs"));
        try
        {
            using var provider = new CosmosBlockChainOASIS("http://127.0.0.1:1", "fixture-chain", "different-configured-key", "fixture-contract");
            if (token)
            {
                var result = await provider.BurnTokenAsync(new Core.Objects.Wallet.Requests.BurnWeb3TokenRequest {
                    TokenAddress = "fixture-token", Amount = 1, OwnerPrivateKey = "test-only-explicit", OwnerSeedPhrase = null, OwnerPublicKey = publicKey });
                Assert.AreEqual(publicKey == "wrong-public", result.IsError, result.Message);
                if (publicKey == "wrong-public") { Assert.IsNull(result.Result); StringAssert.Contains(result.Message, "public key does not match"); }
                else Assert.AreEqual(new string('a',64), result.Result.TransactionResult);
            }
            else
            {
                var result = await provider.BurnNFTAsync(new BurnWeb3NFTRequest {
                    NFTTokenAddress = "fixture-contract#fixture-token", OwnerPrivateKey = "test-only-explicit", OwnerSeedPhrase = null, OwnerPublicKey = publicKey });
                Assert.AreEqual(publicKey == "wrong-public", result.IsError, result.Message);
                if (publicKey == "wrong-public") { Assert.IsNull(result.Result); StringAssert.Contains(result.Message, "public key does not match"); }
                else Assert.AreEqual(new string('a',64), result.Result.TransactionResult);
            }
        }
        finally { Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE", previous); }
    }

    [DataTestMethod]
    [DataRow(null, "fixture-contract#fixture-token", false)]
    [DataRow(" ", "fixture-contract#fixture-token", false)]
    [DataRow("fixture-contract#fixture-token", "fixture-contract#fixture-token", false)]
    [DataRow("fixture-contract#different-token", "fixture-contract#fixture-token", true)]
    [DataRow(" ", null, true)]
    public async Task NftSendRequiresAgreementBetweenNonblankAddressSelectors(string? first, string? second, bool rejected)
    {
        var previous = Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE", Path.Combine(AppContext.BaseDirectory, "Fixtures", "nft-signer.mjs"));
        try
        {
            using var provider = new CosmosBlockChainOASIS("http://127.0.0.1:1", "fixture-chain", "different-configured-key", "fixture-contract");
            var result = await provider.SendNFTAsync(new SendWeb3NFTRequest { TokenAddress = first, FromNFTTokenAddress = second,
                FromWalletAddress = "fixture-owner", ToWalletAddress = "fixture-recipient", OwnerPrivateKey = "test-only-explicit", Amount = 1 });
            Assert.IsTrue(result.IsError);
            if (rejected) { Assert.IsNull(result.Result); StringAssert.Contains(result.Message, "consistent Cosmos NFT address"); }
            else {
                Assert.AreEqual(new string('a',64), result.Result.TransactionResult); StringAssert.Contains(result.Message, "readback failed");
                Assert.IsInstanceOfType<CosmosNativeMutationReconciliationException>(result.Exception);
                var evidence = (CosmosNativeMutationReconciliationException)result.Exception;
                Assert.AreEqual(new string('a',64), evidence.OriginalTransactionId);
                Assert.AreEqual(true, evidence.ExecutionSucceeded);
                Assert.IsNotNull(evidence.InnerException);
                Assert.IsInstanceOfType<Core.Interfaces.INativeMutationReconciliationRequired>(evidence);
            }
        }
        finally { Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE", previous); }
    }

    // NFTManager.ValidateNFTRequest is the one recipient rule: it accepts any wallet linked to the recipient avatar (not
    // only its default) and sets SendToAddressAfterMinting. The provider mints to that address and looks up no wallet.
    [TestMethod]
    public async Task MintToAnAddressLinkedToTheRecipientAvatarUsesThatAddress()
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try
        {
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1","fixture-chain","test-only-explicit","fixture-contract");
            var recipientAvatar=Guid.NewGuid();
            var result=await provider.MintNFTAsync(new MintWeb3NFTRequest { NFTStandardType=Core.Enums.NFTStandardType.OASISCosmWasm, Title="Linked recipient",Price=12.5m,Discount=2m,
                RoyaltyPercentage=7,MemoText="mint memo",SendToAvatarAfterMintingId=recipientAvatar,SendToAvatarAfterMintingUsername="recipient",
                SendToAvatarAfterMintingEmail="recipient@example.invalid",SendToAddressAfterMinting="linked-recipient" });
            Assert.IsFalse(result.IsError,result.Message);
            Assert.AreEqual("linked-recipient",result.Result.Web3NFT.SendToAddressAfterMinting);
            Assert.AreEqual(recipientAvatar,result.Result.Web3NFT.CurrentOwnerAvatarId);
        }
        finally {Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }

    // A recipient avatar with no address never passed the manager's rule, so it is refused before anything is signed,
    // and the NFT is never minted to the signer instead.
    [DataTestMethod]
    [DataRow("id")]
    [DataRow("username")]
    [DataRow("email")]
    public async Task MintToARecipientAvatarWithoutAnAddressIsRefusedBeforeSigning(string selector)
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try
        {
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1","fixture-chain","test-only-explicit","fixture-contract");
            var result=await provider.MintNFTAsync(new MintWeb3NFTRequest { NFTStandardType=Core.Enums.NFTStandardType.OASISCosmWasm, Title="No address",
                Price=12.5m,Discount=2m,RoyaltyPercentage=7,MemoText="mint memo",
                SendToAvatarAfterMintingId=selector=="id"?Guid.NewGuid():Guid.Empty,
                SendToAvatarAfterMintingUsername=selector=="username"?"recipient":null,
                SendToAvatarAfterMintingEmail=selector=="email"?"recipient@example.invalid":null });
            Assert.IsTrue(result.IsError);Assert.IsNull(result.Result);
            StringAssert.Contains(result.Message,"SendToAddressAfterMinting");
        }
        finally {Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }

    [TestMethod]
    public async Task MintPreservesEconomicAndSaleMetadataInSerializedRequest()
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try
        {
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1","fixture-chain","test-only-explicit","fixture-contract");
            var result=await provider.MintNFTAsync(new MintWeb3NFTRequest { NFTStandardType=Core.Enums.NFTStandardType.OASISCosmWasm, Title="Economic metadata",Price=12.5m,Discount=2m,
                RoyaltyPercentage=7,IsForSale=true,SaleStartDate=DateTime.UnixEpoch,SaleEndDate=DateTime.UnixEpoch.AddDays(1),MemoText="mint memo" });
            Assert.IsFalse(result.IsError,result.Message);Assert.IsNotNull(result.Result.Web3NFT);
            Assert.AreEqual(Core.Enums.NFTStandardType.OASISCosmWasm, result.Result.Web3NFT.NFTStandardType.Value);
            Assert.AreEqual(12.5m,result.Result.Web3NFT.Price);
            Assert.AreEqual(7,result.Result.Web3NFT.RoyaltyPercentage);
            Assert.AreEqual(700u,result.Result.Web3NFT.SellerFeeBasisPoints);
            Assert.AreEqual(DateTime.UnixEpoch,result.Result.Web3NFT.SaleStartDate);
        }
        finally {Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }

    [DataTestMethod]
    [DataRow(-1, 0)]
    [DataRow(0, 101)]
    [DataRow(0, -1)]
    public async Task InvalidMintEconomicsAreRejectedBeforeSdkAccess(int price, int royalty)
    {
        using var provider=new CosmosBlockChainOASIS();
        var result=await provider.MintNFTAsync(new MintWeb3NFTRequest { Price=price,RoyaltyPercentage=royalty });
        Assert.IsTrue(result.IsError);Assert.IsNull(result.Result);
        StringAssert.Contains(result.Message,"royalty percentage");
    }

    [TestMethod]
    public async Task MintRejectsForeignOnChainProviderBeforeSdkAccess()
    {
        using var provider=new CosmosBlockChainOASIS();
        var result=await provider.MintNFTAsync(new MintWeb3NFTRequest { OnChainProvider=Core.Enums.ProviderType.SuiOASIS });
        Assert.IsTrue(result.IsError);Assert.IsNull(result.Result);
        StringAssert.Contains(result.Message,"OnChainProvider");
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("fixture-public")]
    [DataRow("wrong-public")]
    public async Task ExplicitSignerOverridesConfiguredKeyAndPublicMismatchFailsBeforeTransfer(string? publicKey)
    {
        var previous=Environment.GetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE");
        Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",Path.Combine(AppContext.BaseDirectory,"Fixtures","nft-signer.mjs"));
        try
        {
            using var provider=new CosmosBlockChainOASIS("http://127.0.0.1:1","fixture-chain","different-configured-key","fixture-contract");
            var result=await provider.SendNFTAsync(new SendWeb3NFTRequest { FromWalletAddress="fixture-owner",ToWalletAddress="fixture-recipient",
                FromNFTTokenAddress="fixture-contract#fixture-token",OwnerPrivateKey="test-only-explicit",OwnerPublicKey=publicKey,Amount=1 });
            Assert.IsTrue(result.IsError);
            if(publicKey=="wrong-public")
            {
                Assert.IsNull(result.Result);StringAssert.Contains(result.Message,"public key does not match");
            }
            else
            {
                Assert.IsNotNull(result.Result);Assert.AreEqual(new string('a',64),result.Result.TransactionResult);
                Assert.AreEqual(new string('a',64),result.Result.SendNFTTransactionResult);
                StringAssert.Contains(result.Message,new string('a',64));
            }
            Assert.IsFalse(result.Message.Contains("test-only-explicit"));
        }
        finally {Environment.SetEnvironmentVariable("OASIS_COSMOS_SDK_BRIDGE",previous);}
    }
}
