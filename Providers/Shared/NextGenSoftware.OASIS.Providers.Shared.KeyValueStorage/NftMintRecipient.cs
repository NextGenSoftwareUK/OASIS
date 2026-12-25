using System;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Picks the address a provider mints to. NFTManager.ValidateNFTRequest is the one recipient rule: with a
/// recipient avatar it checks an explicit address is one of that avatar's linked wallets for the chain (any linked
/// wallet, not only the default) or, with no address, resolves the avatar's single default wallet, and it sets
/// SendToAddressAfterMinting. A provider therefore never looks up recipient wallets itself. It mints to the address
/// the manager set, refuses a recipient avatar that arrives without one, and mints to the minter only when no
/// recipient was given. Address syntax stays with each provider.</summary>
public static class NftMintRecipient
{
    public static OASISResult<string> Resolve(IMintWeb3NFTRequest request,string minterAddress)
    {
        var result=new OASISResult<string>();
        if(request==null){OASISErrorHandling.HandleError(ref result,"The NFT mint request is required.");return result;}
        if(!string.IsNullOrWhiteSpace(request.SendToAddressAfterMinting)){result.Result=request.SendToAddressAfterMinting;return result;}
        if(request.SendToAvatarAfterMintingId!=Guid.Empty||!string.IsNullOrWhiteSpace(request.SendToAvatarAfterMintingUsername)
            ||!string.IsNullOrWhiteSpace(request.SendToAvatarAfterMintingEmail))
        {
            OASISErrorHandling.HandleError(ref result,"A recipient avatar was given without SendToAddressAfterMinting. Mint through the NFT manager: "
                +"it checks the address is linked to the recipient avatar (or uses the avatar's default wallet) and sets SendToAddressAfterMinting.");
            return result;
        }
        if(string.IsNullOrWhiteSpace(minterAddress)){OASISErrorHandling.HandleError(ref result,"No recipient or minter wallet address is available.");return result;}
        result.Result=minterAddress;
        return result;
    }
}
