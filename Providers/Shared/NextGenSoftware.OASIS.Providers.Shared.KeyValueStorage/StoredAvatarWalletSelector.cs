using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Stored credential selection; never decrypts, logs or exposes the selector.</summary>
public static class StoredAvatarWalletSelector
{
    public static Task<OASISResult<IAvatar>> SelectAsync(string key,bool privateKey,int version,
        Func<int,Task<OASISResult<IEnumerable<IAvatar>>>> load)
        => privateKey
            ? SelectMatchingAsync(key,version,load,avatar=>avatar.ProviderWallets?.Values.Any(wallets=>
                wallets?.Any(wallet=>wallet!=null && string.Equals(wallet.PrivateKey,key,StringComparison.Ordinal))==true)==true)
            : ReadAsync(key,version,load,avatars=>AvatarPublicKeyOwner.Resolve(avatars,key));

    public static Task<OASISResult<IAvatar>> SelectMatchingAsync(string key,int version,
        Func<int,Task<OASISResult<IEnumerable<IAvatar>>>> load,Func<IAvatar,bool> matchesSelector)
        => ReadAsync(key,version,load,avatars=>
        {
            ArgumentNullException.ThrowIfNull(matchesSelector);
            var matches=avatars.Select(avatar=>avatar ?? throw new InvalidDataException("Avatar collection contains a null record."))
                .Where(avatar=>!avatar.IsDeleted && matchesSelector(avatar))
                .Take(2).ToList();
            if(matches.Count>1) throw new StorageIdentityAmbiguousException();
            return matches.Count==1
                ? new OASISResult<IAvatar> {Result=matches[0],IsLoaded=true,LoadedCount=1}
                : new OASISResult<IAvatar> {IsError=true,ErrorCode=OASISResultErrorCodes.RecordNotFound,Message="No avatar matches the credential selector."};
        });

    private static async Task<OASISResult<IAvatar>> ReadAsync(string key,int version,
        Func<int,Task<OASISResult<IEnumerable<IAvatar>>>> load,Func<IEnumerable<IAvatar>,OASISResult<IAvatar>> select)
    {
        var result=new OASISResult<IAvatar>();
        try
        {
            if(string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A nonempty avatar credential selector is required.",nameof(key));
            if(version!=0) throw new ArgumentOutOfRangeException(nameof(version),"Credential selectors require latest version zero; archived records are not authentication authority.");
            var source=await load(version);
            if(source==null) throw new InvalidDataException("Avatar collection result is missing.");
            if(source.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IAvatar>,IAvatar>(source);
            if(source.Result==null) throw new InvalidDataException("Avatar collection payload is missing.");
            return select(source.Result);
        }
        catch(Exception cause)
        {
            OASISErrorHandling.HandleError(ref result,"Avatar credential lookup failed.",cause);
            if(cause is StorageIdentityAmbiguousException) result.ErrorCode=OASISResultErrorCodes.AmbiguousIdentity;
            else if(cause is ArgumentException || cause is NotSupportedException) result.ErrorCode="HYPERDRIVE_PAYLOAD_INVALID";
        }
        return result;
    }
}
