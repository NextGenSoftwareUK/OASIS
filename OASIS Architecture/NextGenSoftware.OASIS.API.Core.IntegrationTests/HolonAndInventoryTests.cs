using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Core.IntegrationTests;

/// <summary>Holon save, load, change and delete, and an avatar's inventory, as stored by a real provider.</summary>
public sealed class HolonAndInventoryTests
{
    [Fact]
    public async Task AHolonCanBeSavedChangedAndDeleted()
    {
        using var rig = await LocalFileRig.StartAsync();
        var avatar = Guid.NewGuid();
        var holons = new HolonManager(rig.Store, rig.Dna);
        var holon = new Holon { Name = "first", Description = "d", MetaData = new Dictionary<string, object> { ["key"] = "value" } };

        var saved = await holons.SaveHolonAsync(holon, avatar);
        Assert.False(saved.IsError, saved.Message);
        Guid id = saved.Result.Id;
        var loaded = (await holons.LoadHolonAsync(id)).Result;
        Assert.Equal("first", loaded.Name);
        Assert.Equal("value", loaded.MetaData["key"]?.ToString());

        loaded.Name = "second";
        var changed = await holons.SaveHolonAsync(loaded, avatar);
        Assert.False(changed.IsError, changed.Message);
        Assert.Equal("second", (await holons.LoadHolonAsync(id)).Result.Name);

        var deleted = await holons.DeleteHolonAsync(id, avatar, softDelete: false);
        Assert.False(deleted.IsError, deleted.Message);
        Assert.Null((await holons.LoadHolonAsync(id)).Result);
    }

    [Fact]
    public async Task AnInventoryItemCanBeAddedListedAndRemoved()
    {
        using var rig = await LocalFileRig.StartAsync();
        var avatarId = Guid.NewGuid();
        var stored = await rig.Store.SaveAvatarDetailAsync(new AvatarDetail { Id = avatarId, Username = "holder", Inventory = new List<IInventoryItem>() });
        Assert.False(stored.IsError, stored.Message);
        var avatars = AvatarManager.Instance;

        var added = await avatars.AddItemToAvatarInventoryAsync(avatarId, new InventoryItem { Id = Guid.NewGuid(), Name = "Lantern", Description = "brass" });
        Assert.False(added.IsError, added.Message);

        var listed = await avatars.GetAvatarInventoryAsync(avatarId);
        Assert.False(listed.IsError, listed.Message);
        var item = Assert.Single(listed.Result);
        Assert.Equal("Lantern", item.Name);
        Assert.Equal("brass", item.Description);

        var removed = await avatars.RemoveItemFromAvatarInventoryAsync(avatarId, item.Id);
        Assert.False(removed.IsError, removed.Message);
        Assert.Empty((await avatars.GetAvatarInventoryAsync(avatarId)).Result);
    }
}
