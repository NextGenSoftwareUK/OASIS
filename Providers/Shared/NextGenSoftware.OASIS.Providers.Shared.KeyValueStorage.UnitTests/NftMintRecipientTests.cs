using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

// NFTManager.ValidateNFTRequest is the one recipient rule: it checks an explicit address is linked to the recipient
// avatar (any linked wallet, not only the default) or resolves the avatar's single default wallet, and sets
// SendToAddressAfterMinting. A provider only picks the address the manager set, and never looks up wallets itself.
[TestClass]
public class NftMintRecipientTests
{
    private static MintWeb3NFTRequest Request(string selector,string address=null)=>new(){
        SendToAddressAfterMinting=address,
        SendToAvatarAfterMintingId=selector is "id" or "all"?Guid.NewGuid():Guid.Empty,
        SendToAvatarAfterMintingUsername=selector is "username" or "all"?"recipient":null,
        SendToAvatarAfterMintingEmail=selector is "email" or "all"?"recipient@example.invalid":null};

    // The manager accepts any wallet linked to the recipient avatar; the provider mints to it as given.
    [DataTestMethod][DataRow("id")][DataRow("username")][DataRow("email")][DataRow("all")]
    public void TheAddressTheManagerSetIsUsedWithAnAvatarSelector(string selector)
    {
        var result=NftMintRecipient.Resolve(Request(selector,"linked-non-default-address"),"minter");
        Assert.IsFalse(result.IsError,result.Message);
        Assert.AreEqual("linked-non-default-address",result.Result);
    }

    // An avatar selector with no address never reached the manager's rule, so the provider refuses it rather than
    // pick a wallet with a rule of its own.
    [DataTestMethod][DataRow("id")][DataRow("username")][DataRow("email")][DataRow("all")]
    public void AnAvatarSelectorWithoutTheAddressIsRefusedAndNeverFallsBackToTheMinter(string selector)
    {
        var result=NftMintRecipient.Resolve(Request(selector,"  "),"minter");
        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
        StringAssert.Contains(result.Message,"SendToAddressAfterMinting");
    }

    [DataTestMethod][DataRow(false)][DataRow(true)]
    public void WithNoRecipientTheMinterIsUsedAndADirectAddressAsGiven(bool direct)
    {
        var result=NftMintRecipient.Resolve(new MintWeb3NFTRequest{SendToAddressAfterMinting=direct?"explicit-recipient":null},"minter");
        Assert.IsFalse(result.IsError,result.Message);
        Assert.AreEqual(direct?"explicit-recipient":"minter",result.Result);
    }

    [DataTestMethod][DataRow(null)][DataRow("")][DataRow(" ")]
    public void NoRecipientAndNoMinterAddressIsAnError(string minter)
    {
        var result=NftMintRecipient.Resolve(new MintWeb3NFTRequest(),minter);
        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
    }

    [TestMethod]
    public void AMissingRequestIsAnError()
    {
        var result=NftMintRecipient.Resolve(null,"minter");
        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
    }
}
