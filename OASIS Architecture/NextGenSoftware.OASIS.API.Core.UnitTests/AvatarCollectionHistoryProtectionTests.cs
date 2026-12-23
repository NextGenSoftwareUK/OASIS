using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>An avatar-detail update merges the caller's metadata, so the server's own collection records must be left out of the merge.</summary>
public sealed class AvatarCollectionHistoryProtectionTests
{
    [Theory]
    [InlineData("GeoNFT.CollectionHistory.v1")]
    [InlineData("GeoNFT.CollectionOperationLedger.v1")]
    public void The_collection_history_and_ledger_keys_are_server_owned(string key)
        => Assert.True(AvatarManager.IsServerOwnedAvatarMetaDataKey(key));

    [Theory]
    [InlineData("favouriteGame")]
    [InlineData("geonft.collectionhistory.v1")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_metadata_keys_stay_editable(string? key)
        => Assert.False(AvatarManager.IsServerOwnedAvatarMetaDataKey(key!));
}
