using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;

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

    [Fact]
    public async Task AnItemSentToAClanMovesFromTheSenderWithItsContent()
    {
        using var rig = await LocalFileRig.StartAsync();
        var sender = Guid.NewGuid();
        var item = new InventoryItem
        {
            Id = Guid.NewGuid(), Name = "Lantern", Description = "brass",
            MetaData = new Dictionary<string, object> { ["colour"] = "green" },
        };
        var detail = new AvatarDetail { Id = sender, Username = "sender", Inventory = new List<IInventoryItem> { item } };
        var stored = await rig.Store.SaveAvatarDetailAsync(detail);
        Assert.False(stored.IsError, stored.Message);
        var clan = (await ClanManager.Instance.CreateClanAsync(sender, "Receivers", actingAvatarId: sender)).Result;

        var sent = await ClanManager.Instance.SendItemToClanAsync(sender, clan.Id, "Lantern", actingAvatarId: sender);

        Assert.False(sent.IsError, sent.Message);
        var received = Assert.Single((await ClanManager.Instance.LoadClanAsync(clan.Id)).Result.Inventory);
        Assert.Equal("Lantern", received.Name);
        Assert.Equal("brass", received.Description);
        Assert.Equal("green", received.MetaData["colour"]?.ToString());
        Assert.Empty((await rig.Store.LoadAvatarDetailAsync(sender)).Result.Inventory);
    }
}
