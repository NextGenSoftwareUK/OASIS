using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class TokenAndTombstoneHelperTests
{
    [Theory]
    [InlineData(ProviderType.SolanaOASIS, "SOL")]
    [InlineData(ProviderType.EthereumOASIS, "ETH")]
    [InlineData(ProviderType.BaseOASIS, "ETH")]
    [InlineData(ProviderType.BitcoinOASIS, "BTC")]
    [InlineData(ProviderType.XRPLOASIS, "XRP")]
    [InlineData(ProviderType.TelegramOASIS, "TON")]
    [InlineData(ProviderType.MongoDBOASIS, "")]
    public void TokenForProvider_MapsKnownChainsAndLeavesOthersEmpty(ProviderType provider, string token) =>
        Assert.Equal(token, TokenHelper.GetTokenForProvider(provider));

    [Fact]
    public void Tombstone_AttachRejectsNullsAndFailedDeletions()
    {
        var snapshot = new AvatarTombstone(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid());
        Assert.Throws<ArgumentNullException>(() => AvatarTombstoneEvidence.Attach(null!, snapshot));
        Assert.Throws<ArgumentNullException>(() => AvatarTombstoneEvidence.Attach(new OASISResult<bool> { Result = true }, null!));
        Assert.Throws<InvalidOperationException>(() => AvatarTombstoneEvidence.Attach(new OASISResult<bool> { Result = false }, snapshot));
        Assert.Throws<InvalidOperationException>(() => AvatarTombstoneEvidence.Attach(new OASISResult<bool> { Result = true, IsError = true }, snapshot));
    }

    [Fact]
    public void Tombstone_EvidenceIsReadableOnceAttachedAndCannotBeReplaced()
    {
        var committed = new OASISResult<bool> { Result = true };
        var snapshot = new AvatarTombstone(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid());

        Assert.False(AvatarTombstoneEvidence.TryGet(committed, out _));
        AvatarTombstoneEvidence.Attach(committed, snapshot);

        Assert.True(AvatarTombstoneEvidence.TryGet(committed, out var read));
        Assert.Same(snapshot, read);
        Assert.Throws<InvalidOperationException>(() => AvatarTombstoneEvidence.Attach(committed, new AvatarTombstone(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid())));
        Assert.False(AvatarTombstoneEvidence.TryGet<bool>(null!, out _));
    }

    [Fact]
    public void Tombstone_TransferCopiesEvidenceOnlyToASuccessfulOtherResult()
    {
        var source = new OASISResult<bool> { Result = true };
        var snapshot = new AvatarTombstone(Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid());
        AvatarTombstoneEvidence.Attach(source, snapshot);

        var ok = new OASISResult<string>();
        var failed = new OASISResult<string> { IsError = true };
        AvatarTombstoneEvidence.Transfer(source, ok);
        AvatarTombstoneEvidence.Transfer(source, failed);

        Assert.True(AvatarTombstoneEvidence.TryGet(ok, out var copied));
        Assert.Same(snapshot, copied);
        Assert.False(AvatarTombstoneEvidence.TryGet(failed, out _));
        Assert.Throws<ArgumentNullException>(() => AvatarTombstoneEvidence.Transfer<bool, string>(source, null!));
    }
}
