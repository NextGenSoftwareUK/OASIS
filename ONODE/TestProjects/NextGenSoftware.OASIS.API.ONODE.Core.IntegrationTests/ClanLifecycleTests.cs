using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>Creating, renaming and deleting a clan, and its member list, as stored by a real provider.</summary>
public sealed class ClanLifecycleTests
{
    [Fact]
    public async Task AClanCanBeCreatedChangedAndDeleted()
    {
        using var rig = await LocalFileRig.StartAsync();
        var owner = Guid.NewGuid();
        var member = Guid.NewGuid();
        var clans = ClanManager.Instance;

        var created = await clans.CreateClanAsync(owner, "First name", "first", actingAvatarId: owner);
        Assert.False(created.IsError, created.Message);
        Guid id = created.Result.Id;

        var clan = (await clans.LoadClanAsync(id)).Result;
        Assert.Equal("First name", clan.Name);
        Assert.Equal(owner, clan.OwnerAvatarId);

        clan.Name = "Second name";
        clan.Description = "second";
        var updated = await clans.UpdateClanAsync(clan, actingAvatarId: owner);
        Assert.False(updated.IsError, updated.Message);
        var reloaded = (await clans.LoadClanAsync(id)).Result;
        Assert.Equal("Second name", reloaded.Name);
        Assert.Equal("second", reloaded.Description);
        Assert.Equal(id, (await clans.LoadClanByNameAsync("Second name")).Result.Id);

        var added = await clans.AddAvatarToClanAsync(id, member, actingAvatarId: owner);
        Assert.False(added.IsError, added.Message);
        Assert.Contains(member, (await clans.GetClanMembersAsync(id)).Result);
        var removed = await clans.RemoveAvatarFromClanAsync(id, member, actingAvatarId: owner);
        Assert.False(removed.IsError, removed.Message);
        Assert.DoesNotContain(member, (await clans.GetClanMembersAsync(id)).Result);
        Assert.Contains(owner, (await clans.GetClanMembersAsync(id)).Result);

        var deleted = await clans.DeleteClanAsync(id, actingAvatarId: owner);
        Assert.False(deleted.IsError, deleted.Message);
        Assert.Null((await clans.LoadClanAsync(id)).Result);
        Assert.Null((await clans.LoadClanByNameAsync("Second name")).Result);
    }

    [Fact]
    public async Task ASecondClanWithTheSameNameIsRefused()
    {
        using var rig = await LocalFileRig.StartAsync();
        var owner = Guid.NewGuid();

        Assert.False((await ClanManager.Instance.CreateClanAsync(owner, "Taken", actingAvatarId: owner)).IsError);

        Assert.True((await ClanManager.Instance.CreateClanAsync(owner, "Taken", actingAvatarId: owner)).IsError);
    }
}
