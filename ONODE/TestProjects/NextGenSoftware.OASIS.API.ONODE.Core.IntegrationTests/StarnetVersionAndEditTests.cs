using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.STAR.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>Publishing a second version of an item, and editing an item by its id, as stored by a real provider.</summary>
public sealed class StarnetVersionAndEditTests
{
    private readonly Guid _avatar = Guid.NewGuid();

    private async Task<(OAPPManager Manager, string Source, Guid Id)> NewItemAsync(LocalFileRig rig)
    {
        // The managers load the publishing avatar, so it has to exist in the store.
        var saved = await rig.Store.SaveAvatarAsync(new NextGenSoftware.OASIS.API.Core.Holons.Avatar
        {
            Id = _avatar, Username = "publisher-" + _avatar.ToString("N")[..8], Email = $"{_avatar:N}@example.invalid", IsActive = true,
            Verified = DateTime.UtcNow, AvatarType = new NextGenSoftware.Utilities.EnumValue<AvatarType>(AvatarType.User)
        });
        Assert.False(saved.IsError, saved.Message);
        ServerFiles.UseLocalMode();
        var manager = new OAPPManager(rig.Store, _avatar, new STARDNA(), rig.Dna);
        string source = Path.Combine(rig.Folder, "source");
        var created = await manager.CreateAsync(_avatar, "versioned", "first description", OAPPType.GeneratedCodeOnly, source);
        Assert.False(created.IsError, created.Message);
        return (manager, source, created.Result.STARNETDNA.Id);
    }

    private async Task<ISTARNETDNA> PublishAsync(OAPPManager manager, LocalFileRig rig, string source, string text, bool edit)
    {
        File.WriteAllText(Path.Combine(source, "app.txt"), text);
        var published = await manager.PublishAsync(_avatar, source, "", Path.Combine(rig.Folder, "published", Guid.NewGuid().ToString("N")), edit, true, true, false,
            binaryProviderType: ProviderType.None);
        Assert.False(published.IsError, published.Message);
        return published.Result.STARNETDNA;
    }

    private static void RaiseVersion(string source, string version)
    {
        string file = Directory.GetFiles(source, "*DNA.json", SearchOption.AllDirectories).Single();
        var dna = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.True(dna.ContainsKey("Version"), file + " has no Version");
        dna["Version"] = version;
        File.WriteAllText(file, dna.ToJsonString());
    }

    [Fact]
    public async Task ASecondVersionCanBePublishedAndBothStayLoadable()
    {
        using var rig = await LocalFileRig.StartAsync();
        var (manager, source, id) = await NewItemAsync(rig);

        var first = await PublishAsync(manager, rig, source, "one", edit: false);
        // A new version must carry a higher number in the source DNA than the one already published.
        RaiseVersion(source, "1.0.1");
        var second = await PublishAsync(manager, rig, source, "two", edit: false);

        Assert.NotEqual(first.Version, second.Version);
        Assert.Equal(first.VersionSequence + 1, second.VersionSequence);
        var versions = await manager.LoadVersionsAsync(_avatar, id);
        Assert.False(versions.IsError, versions.Message);
        var bySequence = versions.Result.ToDictionary(v => v.STARNETDNA.VersionSequence, v => v.STARNETDNA);
        Assert.Equal(first.Version, bySequence[first.VersionSequence].Version);
        Assert.Equal(second.Version, bySequence[second.VersionSequence].Version);
        Assert.Equal(second.Version, (await manager.LoadAsync(_avatar, id)).Result.STARNETDNA.Version);
    }

    [Fact]
    public async Task AnItemCanBeEditedByItsId()
    {
        using var rig = await LocalFileRig.StartAsync();
        var (manager, _, id) = await NewItemAsync(rig);
        var changed = (await manager.LoadAsync(_avatar, id)).Result.STARNETDNA;
        changed.Description = "second description";

        var edited = await manager.EditAsync(id, (STARNETDNA)changed, _avatar);

        Assert.False(edited.IsError, edited.Message);
        var stored = (await manager.LoadAsync(_avatar, id)).Result.STARNETDNA;
        Assert.Equal("second description", stored.Description);
        Assert.Equal(id, stored.Id);
    }
}
