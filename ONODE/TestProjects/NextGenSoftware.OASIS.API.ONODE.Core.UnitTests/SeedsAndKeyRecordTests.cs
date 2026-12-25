using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// Holons other avatars parent to an avatar never show up as that avatar's SEEDS transactions or key records, and the
/// key-record operations reach only the avatar's own key records. SEEDS transactions are system records written only by a
/// Wizard, for a positive amount, a bounded memo and the stored username.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class SeedsAndKeyRecordTests
{
    private static SeedsManager Seeds(NFTTestWorld world, Guid avatarId) => new(world.Provider, avatarId, world.Dna);

    private static AvatarKeyRecordManager Keys(NFTTestWorld world) => new(new HolonManager(world.Provider, world.Dna));

    [Fact]
    public async Task AHolonPlantedUnderAnAvatarIsNotInItsSeedsTransactions()
    {
        using var world = new NFTTestWorld();
        var avatar = Guid.NewGuid();
        var planter = Guid.NewGuid();
        var planted = new SeedTransaction { Id = Guid.NewGuid(), ParentHolonId = avatar, AvatarId = avatar, Amount = 1_000_000, Memo = "planted", CreatedByAvatarId = planter };
        world.Put(planted);
        world.Seed(planter, HolonType.Holon, avatar);

        var listed = await Seeds(world, avatar).LoadSeedTransactionsForAvatarAsync(avatar);
        var listedSync = Seeds(world, avatar).LoadSeedTransactionsForAvatar(avatar);

        Assert.False(listed.IsError, listed.Message);
        Assert.Empty(listed.Result);
        Assert.Empty(listedSync.Result);
    }

    [Theory]
    [InlineData(5, "memo")]
    [InlineData(-5, "memo")]
    public async Task AnAvatarCannotRecordItsOwnSeedsTransaction(int amount, string memo)
    {
        using var world = new NFTTestWorld();
        var avatar = Guid.NewGuid();
        world.SignIn(avatar);

        var result = await Seeds(world, avatar).SaveSeedTransactionAsync(avatar, "anyone", amount, memo);

        Assert.True(result.IsError);
        Assert.Equal(SeedsManager.RecordRequiresWizardErrorCode, result.ErrorCode);
        Assert.Equal(0, world.Writes);
    }

    [Theory]
    [InlineData(0, "memo")]
    [InlineData(-1, "memo")]
    [InlineData(10, null)]
    public async Task AWizardRecordNeedsAPositiveAmountAndABoundedMemo(int amount, string? memo)
    {
        using var world = new NFTTestWorld();
        var wizard = world.NewWizard();
        var avatar = Guid.NewGuid();
        world.SignIn(wizard);
        memo ??= new string('m', SeedsManager.MaximumMemoLength + 1);

        var result = await Seeds(world, wizard).SaveSeedTransactionAsync(avatar, null!, amount, memo);

        Assert.True(result.IsError);
        Assert.Equal(SeedsManager.InvalidTransactionErrorCode, result.ErrorCode);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task AWizardRecordTakesTheStoredUsernameAndIsListedForTheAvatar()
    {
        using var world = new NFTTestWorld();
        var wizard = world.NewWizard();
        var avatar = Guid.NewGuid();
        world.HasAccount(avatar);
        world.SignIn(wizard);

        var wrongName = await Seeds(world, wizard).SaveSeedTransactionAsync(avatar, "someone-else", 10, "paid");
        var saved = await Seeds(world, wizard).SaveSeedTransactionAsync(avatar, null!, 10, "paid");
        var listed = await Seeds(world, avatar).LoadSeedTransactionsForAvatarAsync(avatar);

        Assert.Equal(SeedsManager.InvalidTransactionErrorCode, wrongName.ErrorCode);
        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("avatar-" + avatar.ToString("N")[..8], saved.Result.AvatarUserName);
        var only = Assert.Single(listed.Result);
        Assert.Equal(10, only.Amount);
        Assert.Equal(avatar, only.AvatarId);
    }

    [Fact]
    public async Task AnOrdinarySaveCannotPlantASeedsTransactionRecord()
    {
        using var world = new NFTTestWorld();
        var avatar = Guid.NewGuid();
        var planter = Guid.NewGuid();
        var forged = new SeedTransaction { ParentHolonId = avatar, AvatarId = avatar, Amount = 99 };
        forged.MetaData[SeedsManager.EntityTypeKey] = SeedsManager.SeedsTransactionEntityType;

        var saved = await new HolonManager(world.Provider, world.Dna).SaveHolonAsync(forged, planter);

        Assert.True(saved.IsError);
        Assert.Equal(0, world.Writes);
    }

    [Fact]
    public async Task AKeyRecordPlantedUnderAnAvatarIsNotListed()
    {
        using var world = new NFTTestWorld();
        var avatar = Guid.NewGuid();
        var planter = Guid.NewGuid();
        world.Seed(planter, HolonType.Holon, avatar, new Dictionary<string, object> { [AvatarKeyRecordManager.KeyRecordKey] = true, [AvatarKeyRecordManager.KeyTypeKey] = "planted" });
        var own = world.Seed(avatar, HolonType.Holon, avatar, new Dictionary<string, object> { [AvatarKeyRecordManager.KeyRecordKey] = true, [AvatarKeyRecordManager.KeyTypeKey] = "mine" });

        var listed = await Keys(world).LoadAllAsync(avatar);

        Assert.False(listed.IsError, listed.Message);
        Assert.Equal(own.Id, Assert.Single(listed.Result).Id);
    }

    [Fact]
    public async Task DeletingAHolonThatIsNotTheCallersKeyRecordFindsNothingAndDeletesNothing()
    {
        using var world = new NFTTestWorld();
        var avatar = Guid.NewGuid();
        var other = Guid.NewGuid();
        var nft = world.Seed(avatar, HolonType.Web4NFT);                          // the caller's own holon, no parent, not a key record
        var parented = world.Seed(other, HolonType.Holon, avatar);                // parented to the caller by someone else
        var othersKey = world.Seed(other, HolonType.Holon, other, new Dictionary<string, object> { [AvatarKeyRecordManager.KeyRecordKey] = true });

        var results = new[]
        {
            await Keys(world).DeleteAsync(nft.Id, avatar),
            await Keys(world).DeleteAsync(parented.Id, avatar),
            await Keys(world).DeleteAsync(othersKey.Id, avatar),
            await Keys(world).DeleteAsync(Guid.NewGuid(), avatar)
        };

        Assert.All(results, r =>
        {
            Assert.True(r.IsError);
            Assert.Equal(OASISResultErrorCodes.RecordNotFound, r.ErrorCode);
            Assert.Equal(AvatarKeyRecordManager.NotFoundMessage, r.Message);
        });
        Assert.Equal(0, world.Deletes);
        Assert.True(world.Contains(nft.Id) && world.Contains(parented.Id) && world.Contains(othersKey.Id));
    }

    [Fact]
    public async Task AWizardCannotUpdateAnotherAvatarsKeyRecord()
    {
        using var world = new NFTTestWorld();
        var wizard = world.NewWizard();
        var other = Guid.NewGuid();
        var othersKey = world.Seed(other, HolonType.Holon, other, new Dictionary<string, object> { [AvatarKeyRecordManager.KeyRecordKey] = true, [AvatarKeyRecordManager.KeyTypeKey] = "theirs" });
        string before = world.Snapshot(othersKey.Id);
        world.SignIn(wizard);

        var result = await Keys(world).UpdateAsync(othersKey.Id, wizard, "renamed", "wizard");

        Assert.Equal(OASISResultErrorCodes.RecordNotFound, result.ErrorCode);
        Assert.Equal(before, world.Snapshot(othersKey.Id));
    }

    [Fact]
    public async Task AnAvatarCreatesUpdatesAndDeletesItsOwnKeyRecord()
    {
        using var world = new NFTTestWorld();
        var avatar = Guid.NewGuid();
        world.SignIn(avatar);
        var keys = Keys(world);

        var created = await keys.CreateAsync(avatar, "signing", "ed25519");
        Assert.False(created.IsError, created.Message);
        var updated = await keys.UpdateAsync(created.Result.Id, avatar, "renamed", "secp256k1");
        Assert.False(updated.IsError, updated.Message);
        Assert.Equal("renamed", world.Load(created.Result.Id).Name);
        Assert.Equal(avatar, world.Load(created.Result.Id).CreatedByAvatarId);
        var deleted = await keys.DeleteAsync(created.Result.Id, avatar);
        Assert.False(deleted.IsError, deleted.Message);
    }
}
