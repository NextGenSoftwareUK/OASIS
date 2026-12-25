using System.Reflection;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Objects;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>STARNET packages: the local store, downloads, listings, installs and renames are checked against the caller and the stored record.</summary>
[Collection("OASIS singletons")]
public sealed class StarnetPackagesFixTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "starnet-pkgfix-test-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _avatar = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly Dictionary<Guid, IHolon> _holons = new();
    private readonly LocalFolderPackageStore _cloud;
    private readonly OAPPManager _manager;

    public StarnetPackagesFixTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", Path.Combine(_root, "store"));
        ServerFiles.UseLocalMode();
        _cloud = new LocalFolderPackageStore(Path.Combine(_root, "cloud"));
        _manager = ManagerFor(_avatar);
    }

    public void Dispose()
    {
        ServerFiles.ResetToDefault();
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", null);
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private OAPPManager ManagerFor(Guid avatar)
    {
        var manager = StarnetTestManagers.OAPPManager(avatar, _holons, out _, out _);
        manager.PackageCloudStore = _cloud;
        return manager;
    }

    private string At(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    private static object? Call(object target, string name, params object?[] args)
        => target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)!.Invoke(target, args);

    private async Task<OAPP> PublishAsync(OAPPManager manager, Guid avatar, string name)
    {
        string source = At("src", Guid.NewGuid().ToString("N"));
        var created = await manager.CreateAsync(avatar, name, "d", OAPPType.GeneratedCodeOnly, source);
        Assert.False(created.IsError, created.Message);
        File.WriteAllText(Path.Combine(source, "app.txt"), "the package's own file " + Guid.NewGuid());
        var published = await manager.PublishAsync(avatar, source, "", At("pub", Guid.NewGuid().ToString("N")), false, true, true, true, binaryProviderType: ProviderType.None);
        Assert.False(published.IsError, published.Message);
        return published.Result;
    }

    /// <summary>A copy of a stored record with its own id, written straight into the store, as a record saved by another route would be.</summary>
    private OAPP Seed(OAPP from, Action<OAPP> change)
    {
        var copy = (OAPP)StarnetTestManagers.Stored(_holons[from.Id]);
        copy.Id = Guid.NewGuid();
        change(copy);
        copy.STARNETDNA = copy.STARNETDNA; // saves the changed DNA with the record
        _holons[copy.Id] = copy;
        return copy;
    }

    /// <summary>Changes a stored record in place, the way a record written by another route would differ.</summary>
    private void Change(Guid id, Action<OAPP> change)
    {
        var copy = (OAPP)StarnetTestManagers.Stored(_holons[id]);
        change(copy);
        copy.STARNETDNA = copy.STARNETDNA;
        _holons[id] = copy;
    }

    // ── The local package store ────────────────────────────────────────────

    [Fact]
    public void ARecordWithAnotherRecordsIdNameAndVersionNeverReplacesItsStoredPackage()
    {
        var victimDna = new OAPPDNA { Id = Guid.NewGuid(), Name = "Foo", Version = "1.0.0", VersionSequence = 1, PackageSHA256 = new string('a', 64) };
        var victimFile = At("victim.oapp"); File.WriteAllText(victimFile, "the original package");
        Call(_manager, "StoreLocalPackage", victimDna, victimFile);
        string victimStored = (string)Call(_manager, "LocalPackagePath", victimDna)!;

        var other = new OAPPDNA { Id = victimDna.Id, Name = "Foo", Version = "1.0.0", VersionSequence = 1, PackageSHA256 = new string('b', 64) };
        var otherFile = At("other.oapp"); File.WriteAllText(otherFile, "a different package");
        Call(_manager, "StoreLocalPackage", other, otherFile);

        File.ReadAllText(victimStored).Should().Be("the original package");
        ((string)Call(_manager, "LocalPackagePath", other)!).Should().NotBe(victimStored);
    }

    // ── Downloads ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUnpublishedPackageIsNotDownloadedByAnotherAvatarById(bool sync)
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        Assert.False((await _manager.UnpublishAsync(_avatar, published)).IsError);
        var theirs = ManagerFor(_other);
        string folder = At("downloads");

        var downloaded = sync ? theirs.Download(_other, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence, folder)
                              : await theirs.DownloadAsync(_other, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence, folder);

        downloaded.IsError.Should().BeTrue();
        Directory.Exists(folder).Should().BeFalse("nothing is written for a record the caller cannot see");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUnpublishedPackageIsNotDownloadedByAnotherAvatarByName(bool sync)
    {
        var published = await PublishAsync(_manager, _avatar, "My App");
        Assert.False((await _manager.UnpublishAsync(_avatar, published)).IsError);
        var theirs = ManagerFor(_other);
        string folder = At("downloads");

        var downloaded = sync ? theirs.Download(_other, "My App", published.STARNETDNA.VersionSequence, folder)
                              : await theirs.DownloadAsync(_other, "My App", published.STARNETDNA.VersionSequence, folder);

        downloaded.IsError.Should().BeTrue();
        Directory.Exists(folder).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APublishedPackageIsDownloadedByNameWhateverItsName(bool sync)
    {
        var published = await PublishAsync(_manager, _avatar, "My App");
        var theirs = ManagerFor(_other);
        string folder = At("downloads");

        var downloaded = sync ? theirs.Download(_other, "My App", published.STARNETDNA.VersionSequence, folder)
                              : await theirs.DownloadAsync(_other, "My App", published.STARNETDNA.VersionSequence, folder);

        downloaded.IsError.Should().BeFalse(downloaded.Message);
    }

    // ── Lists: versions ────────────────────────────────────────────────────

    [Fact]
    public async Task OneRecordWithAnUnreadableVersionDoesNotBreakTheList()
    {
        var good = await PublishAsync(_manager, _avatar, "good");
        var bad = await PublishAsync(_manager, _avatar, "bad");
        Change(bad.Id, h => h.STARNETDNA.Version = "x");

        var all = await _manager.LoadAllAsync(_avatar, null);

        all.IsError.Should().BeFalse(all.Message);
        all.Result.Select(h => h.Id).Should().Contain(new[] { good.Id, bad.Id });
    }

    [Fact]
    public async Task TheLatestVersionIsComparedPartByPart()
    {
        var first = await PublishAsync(_manager, _avatar, "versioned");
        var id = first.STARNETDNA.Id;
        Seed(first, h => { h.STARNETDNA.Version = "1.10.0"; h.STARNETDNA.VersionSequence = 2; h.MetaData["VersionSequence"] = 2; h.MetaData["Version"] = "1.10.0"; });
        Seed(first, h => { h.STARNETDNA.Version = "2.0.0"; h.STARNETDNA.VersionSequence = 3; h.MetaData["VersionSequence"] = 3; h.MetaData["Version"] = "2.0.0"; });
        Change(first.Id, h => h.STARNETDNA.Version = "1.2.0");

        var all = await _manager.LoadAllAsync(_avatar, null);

        all.IsError.Should().BeFalse(all.Message);
        all.Result.Where(h => h.STARNETDNA.Id == id).Should().ContainSingle().Which.STARNETDNA.Version.Should().Be("2.0.0");
    }

    [Fact]
    public async Task ARecordWithoutAStarnetIdNeverTakesAnotherRecordsPlace()
    {
        var one = await PublishAsync(_manager, _avatar, "one");
        var two = await PublishAsync(_manager, _avatar, "two");
        Change(two.Id, h => h.MetaData.Remove("STARNETHolonId"));

        var all = await _manager.LoadAllAsync(_avatar, null);

        all.Result.Select(h => h.Id).Should().Contain(new[] { one.Id, two.Id });
    }

    // ── Installed records ──────────────────────────────────────────────────

    [Fact]
    public async Task AnotherAvatarCannotUninstallOrLoadMyInstalledRecord()
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        var installed = await _manager.InstallAsync(_avatar, published.STARNETDNA.PublishedPath, At("i"), true, null, false, ProviderType.Default);
        Assert.False(installed.IsError, installed.Message);
        string folder = installed.Result.InstalledPath;
        var theirs = ManagerFor(_other);

        var uninstalled = await theirs.UninstallAsync(_other, installed.Result, "err", ProviderType.Default);
        var byId = await theirs.UninstallAsync(_other, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence);
        var loaded = await theirs.LoadInstalledAsync(_other, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence);

        uninstalled.IsError.Should().BeTrue();
        byId.Result.Should().BeNull();
        loaded.Result.Should().BeNull();
        Directory.Exists(folder).Should().BeTrue("the installer's folder is untouched");
        (await _manager.LoadInstalledAsync(_avatar, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence)).Result.Should().NotBeNull();
    }

    [Fact]
    public async Task TheInstallerCanUninstallTheirOwnRecordById()
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        var installed = await _manager.InstallAsync(_avatar, published.STARNETDNA.PublishedPath, At("i"), true, null, false, ProviderType.Default);
        Assert.False(installed.IsError, installed.Message);

        var uninstalled = await _manager.UninstallAsync(_avatar, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence);

        uninstalled.IsError.Should().BeFalse(uninstalled.Message);
        Directory.Exists(installed.Result.InstalledPath).Should().BeFalse();
    }

    // ── Renames ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("..\\moved")]
    [InlineData("../moved")]
    [InlineData("a/b")]
    public async Task ARenameNeverMovesAFolderOutOfItsParent(string newName)
    {
        var created = await _manager.CreateAsync(_avatar, "brick", "d", OAPPType.GeneratedCodeOnly, At("src", "brick"));
        Assert.False(created.IsError, created.Message);
        string source = created.Result.STARNETDNA.SourcePath;
        Directory.Exists(source).Should().BeTrue();
        var edit = new OAPPDNA { Name = newName, Description = "d" };

        var edited = await _manager.EditAsync(created.Result.Id, edit, _avatar);

        edited.IsError.Should().BeTrue();
        Directory.Exists(source).Should().BeTrue("the source folder stays where it is");
        Directory.Exists(At("moved")).Should().BeFalse();
        Directory.Exists(At("src", "moved")).Should().BeFalse();
    }
}
