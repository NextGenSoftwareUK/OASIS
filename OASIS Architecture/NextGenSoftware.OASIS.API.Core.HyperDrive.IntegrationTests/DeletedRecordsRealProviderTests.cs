using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// Soft-deleted holons and avatars on real engines: the provider returns them with their mark, the managers' loads leave them out.
/// </summary>
public sealed class DeletedRecordsRealProviderTests(HolonsByIdsStores stores) : IClassFixture<HolonsByIdsStores>
{
    public static TheoryData<ProviderType> Engines => new() { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS, ProviderType.LocalFileOASIS };

    private async Task DeleteAsync(ProviderType type, IHolon holon, Guid owner)
    {
        var deleted = await stores.Manager(type).DeleteHolonAsync(holon.Id, owner);
        Assert.False(deleted.IsError, deleted.Message);
    }

    [Theory, MemberData(nameof(Engines))]
    public async Task ADeletedHolonIsLeftOutOfEveryLoadUnlessItIsAskedFor(ProviderType type)
    {
        Guid owner = Guid.NewGuid();
        var parent = await stores.SaveAsync(type, owner);
        var live = await stores.SaveAsync(type, owner, parent: parent.Id);
        var gone = await stores.SaveAsync(type, owner, parent: parent.Id);
        var manager = stores.Manager(type);
        await DeleteAsync(type, gone, owner);

        var single = await manager.LoadHolonAsync(gone.Id);
        Assert.True(single.IsError); Assert.Null(single.Result); Assert.Equal(DeletedRecords.ErrorCode, single.ErrorCode);
        Assert.True((await DeletedRecords.ReadAsync(() => manager.LoadHolonAsync(gone.Id))).Result.IsDeleted);

        var several = await manager.LoadHolonsByIdsAsync(new[] { gone.Id, live.Id }, owner);
        Assert.False(several.IsError, several.Message);
        Assert.Equal(live.Id, Assert.Single(several.Result.Holons).Id); Assert.Equal(new[] { gone.Id }, several.Result.DeletedIds);

        void OnlyTheLiveOne(OASISResult<IEnumerable<IHolon>> list, string load)
        {
            Assert.False(list.IsError, load + ": " + list.Message);
            var ids = list.Result.Select(holon => holon.Id).ToList();
            Assert.True(ids.Contains(live.Id), load); Assert.False(ids.Contains(gone.Id), load);
        }
        OnlyTheLiveOne(await manager.LoadHolonsForParentAsync(parent.Id, systemRead: true), "children of a parent");
        OnlyTheLiveOne(await manager.LoadAllHolonsAsync(systemRead: true), "all holons");
        OnlyTheLiveOne(await manager.LoadHolonsByMetaDataAsync("colour", "blue", systemRead: true), "by metadata");
        var found = await manager.SearchHolonsAsync(gone.Name, owner, searchOnlyForCurrentAvatar: false);
        Assert.DoesNotContain(found.Result ?? Array.Empty<IHolon>(), holon => holon.Id == gone.Id);

        var tree = await manager.LoadHolonAsync(parent.Id, loadChildren: true);
        Assert.False(tree.IsError, tree.Message);
        Assert.Equal(live.Id, Assert.Single(tree.Result.Children).Id);
    }

    [Theory, MemberData(nameof(Engines))]
    public async Task DeletingADeletedHolonAgainStillFindsIt(ProviderType type)
    {
        var owner = Guid.NewGuid(); var holon = await stores.SaveAsync(type, owner);
        await DeleteAsync(type, holon, owner);
        var again = await stores.Manager(type).DeleteHolonAsync(holon.Id, owner);
        Assert.NotEqual(OASISResultErrorCodes.RecordNotFound, again.ErrorCode); Assert.NotEqual(DeletedRecords.ErrorCode, again.ErrorCode);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS, HyperDriveModes.V2)]
    [InlineData(ProviderType.MongoDBOASIS, HyperDriveModes.Legacy)]
    [InlineData(ProviderType.SQLLiteDBOASIS, HyperDriveModes.V2)]
    [InlineData(ProviderType.SQLLiteDBOASIS, HyperDriveModes.Legacy)]
    public async Task ADeletedAvatarIsLeftOutOfEveryLoadAndCannotSignIn(ProviderType type, string mode)
    {
        const string password = "fixture-password-1";
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = mode, StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 } } };
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        dna.OASIS.Security = new SecuritySettings { SecretKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), AvatarPassword = new EncryptionSettings { BCryptEncryptionEnabled = true } };
        var provider = stores.Provider(type);
        var routing = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        routing.RegisterProvider(provider);
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider).IsError);
        // Sign-in issues sessions only for the providers on this list.
        Assert.False(routing.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(new[] { new EnumValue<ProviderType>(type) }).IsError);
        var manager = new AvatarManager(provider, dna, routing);

        var id = Guid.NewGuid(); string name = "deleted-" + id.ToString("N"), email = name + "@example.invalid";
        var saved = await provider.SaveAvatarAsync(new Avatar
        {
            Id = id, Username = name, Email = email, FirstName = "Gone", IsActive = true, Verified = DateTime.UtcNow,
            AvatarType = new EnumValue<AvatarType>(AvatarType.User), Password = BCrypt.Net.BCrypt.HashPassword(password)
        });
        Assert.False(saved.IsError, saved.Message);
        var detail = await provider.SaveAvatarDetailAsync(new AvatarDetail { Id = id, Username = name, Email = email });
        Assert.False(detail.IsError, detail.Message);

        var before = await manager.AuthenticateAsync(name, password, "127.0.0.1");
        Assert.False(before.IsError, before.Message);
        var wrong = await manager.AuthenticateAsync(name, "not-the-password", "127.0.0.1");
        var deleted = await manager.DeleteAvatarAsync(id);
        Assert.False(deleted.IsError, deleted.Message);

        foreach (var hidden in new[] { await manager.LoadAvatarAsync(id), await manager.LoadAvatarAsync(name), await manager.LoadAvatarByEmailAsync(email) })
        {
            Assert.Null(hidden.Result); Assert.True(DeletedRecords.IsNothingToShow(hidden.ErrorCode), hidden.ErrorCode + " " + hidden.Message);
        }
        Assert.True((await DeletedRecords.ReadAsync(() => manager.LoadAvatarAsync(id))).Result.IsDeleted);
        Assert.Null((await manager.LoadAvatarDetailAsync(id)).Result);
        Assert.True((await DeletedRecords.ReadAsync(() => manager.LoadAvatarDetailAsync(id))).Result.IsDeleted);
        Assert.DoesNotContain((await manager.LoadAllAvatarsAsync()).Result, avatar => avatar.Id == id);
        Assert.DoesNotContain((await manager.LoadAllAvatarDetailsAsync()).Result, item => item.Id == id);

        var refused = await manager.AuthenticateAsync(name, password, "127.0.0.1");
        Assert.True(refused.IsError); Assert.Null(refused.Result);
        Assert.Equal((wrong.Message, wrong.ErrorCode), (refused.Message, refused.ErrorCode));
        var refreshed = manager.RefreshToken(before.Result.RefreshToken, "127.0.0.1");
        Assert.True(refreshed.IsError); Assert.Null(refreshed.Result);
    }
}
