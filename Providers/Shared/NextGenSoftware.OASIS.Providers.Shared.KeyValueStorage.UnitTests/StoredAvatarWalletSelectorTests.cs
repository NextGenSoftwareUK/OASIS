using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

[TestClass]
public class StoredAvatarWalletSelectorTests
{
    [DataTestMethod][DataRow(false)][DataRow(true)]
    public async Task SuccessfulSelectionCountsOneRecordNotTheSourceCollection(bool privateKey)
    {
        var avatar=new NextGenSoftware.OASIS.API.Core.Holons.Avatar{Id=Guid.NewGuid(),ProviderWallets=new(){
            [NextGenSoftware.OASIS.API.Core.Enums.ProviderType.OracleDBOASIS]=new List<IProviderWallet>{
                new NextGenSoftware.OASIS.API.Core.Objects.ProviderWallet{PublicKey="owned-public",PrivateKey="owned-private"}}}};
        var deleted=new NextGenSoftware.OASIS.API.Core.Holons.Avatar{Id=Guid.NewGuid(),DeletedDate=DateTime.UtcNow,ProviderWallets=avatar.ProviderWallets};
        var source=new OASISResult<IEnumerable<IAvatar>>(new IAvatar[]{deleted,avatar}){IsLoaded=true,LoadedCount=2};
        var selected=await StoredAvatarWalletSelector.SelectAsync(privateKey?"owned-private":"owned-public",privateKey,0,_=>Task.FromResult(source));
        Assert.IsFalse(selected.IsError);Assert.IsTrue(selected.IsLoaded);Assert.AreEqual(1,selected.LoadedCount);Assert.AreEqual(avatar.Id,selected.Result.Id);
        Assert.AreEqual(2,source.LoadedCount);
        var missing=await StoredAvatarWalletSelector.SelectAsync("owned-absent",privateKey,0,_=>Task.FromResult(source));
        Assert.IsTrue(missing.IsError);Assert.IsFalse(missing.IsLoaded);Assert.AreEqual(0,missing.LoadedCount);Assert.IsNull(missing.Result);
    }

    [DataTestMethod]
    [DataRow(false)] [DataRow(true)]
    public async Task ValidationRunsBeforeStorage(bool privateKey)
    {
        var calls=0;
        Task<OASISResult<IEnumerable<IAvatar>>> Read(int version) {calls++;throw new InvalidOperationException();}
        foreach(var input in new[] {(" ",0),("synthetic",-1),("synthetic",1),("synthetic",int.MaxValue)})
        {
            var result=await StoredAvatarWalletSelector.SelectAsync(input.Item1,privateKey,input.Item2,Read);
            Assert.AreEqual("HYPERDRIVE_PAYLOAD_INVALID",result.ErrorCode);Assert.IsInstanceOfType(result.Exception,typeof(ArgumentException));
            Assert.IsNull(result.Result);
        }
        Assert.AreEqual(0,calls);
    }

    [DataTestMethod]
    [DataRow(false)] [DataRow(true)]
    public async Task NativeErrorAndThrownCauseRemainOriginal(bool privateKey)
    {
        var cause=new InvalidOperationException("owned storage failure");
        var source=new OASISResult<IEnumerable<IAvatar>> {IsError=true,Exception=cause,ErrorCode="OWNED_NATIVE_ERROR",Message="native failed"};
        var result=await StoredAvatarWalletSelector.SelectAsync("synthetic",privateKey,0,_=>Task.FromResult(source));
        Assert.AreSame(cause,result.Exception);Assert.AreEqual(source.ErrorCode,result.ErrorCode);Assert.IsNull(result.Result);
        result=await StoredAvatarWalletSelector.SelectAsync("synthetic",privateKey,0,_=>throw cause);
        Assert.IsTrue(result.IsError);Assert.AreSame(cause,result.Exception);Assert.IsFalse(result.IsLoaded);
    }

    private static IAvatar Lists(string publicKey,string privateKey=null)=>new NextGenSoftware.OASIS.API.Core.Holons.Avatar{Id=Guid.NewGuid(),ProviderWallets=new(){
        [NextGenSoftware.OASIS.API.Core.Enums.ProviderType.EthereumOASIS]=new List<IProviderWallet>{
            new NextGenSoftware.OASIS.API.Core.Objects.ProviderWallet{PublicKey=publicKey,PrivateKey=privateKey}}}};

    private static Task<OASISResult<IAvatar>> SelectPublic(params IAvatar[] avatars)
        =>StoredAvatarWalletSelector.SelectAsync("owned-public",false,0,_=>Task.FromResult(new OASISResult<IEnumerable<IAvatar>>(avatars)));

    [TestMethod]
    public async Task WatchOnlyClaimsNeverHideTheAvatarThatHoldsTheKey()
    {
        var owner=Lists("owned-public","owned-encrypted-key");
        foreach(var order in new[] {new[] {Lists("owned-public"),owner},new[] {owner,Lists("owned-public")},
            new[] {Lists("owned-public"),Lists("owned-public"),owner,Lists("owned-public")}})
        {
            var selected=await SelectPublic(order);
            Assert.IsFalse(selected.IsError,selected.Message);Assert.AreEqual(owner.Id,selected.Result.Id);Assert.AreEqual(1,selected.LoadedCount);
        }
    }

    [TestMethod]
    public async Task TwoAvatarsThatHoldTheKeyStayAmbiguous()
    {
        var result=await SelectPublic(Lists("owned-public","first"),Lists("owned-public"),Lists("owned-public","second"));
        Assert.AreEqual(OASISResultErrorCodes.AmbiguousIdentity,result.ErrorCode);Assert.IsNull(result.Result);
    }

    [TestMethod]
    public async Task SeveralWatchOnlyClaimsProveNothing()
    {
        var result=await SelectPublic(Lists("owned-public"),Lists("owned-public"));
        Assert.IsTrue(result.IsError);Assert.AreEqual("WALLET_OWNERSHIP_NOT_PROVEN",result.ErrorCode);Assert.IsNull(result.Result);Assert.IsFalse(result.IsLoaded);
    }

    [TestMethod]
    public async Task AStoreThatKeepsNoPrivateKeysStillReturnsItsOnlyClaimant()
    {
        // Network stores hold avatar records without private keys. The manager checks the wallet store for proof.
        var only=Lists("owned-public");
        var result=await SelectPublic(only,Lists("another-key"));
        Assert.IsFalse(result.IsError,result.Message);Assert.AreEqual(only.Id,result.Result.Id);
    }
}
