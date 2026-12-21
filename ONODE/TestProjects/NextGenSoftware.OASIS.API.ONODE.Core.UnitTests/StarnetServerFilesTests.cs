using System.IO.Compression;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.STAR.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>On a shared server a SmartBrick's paths must never reach files the server did not make for it.</summary>
[CollectionDefinition("OASIS singletons", DisableParallelization = true)]
public sealed class OasisSingletonsCollection { }

[Collection("OASIS singletons")]
public sealed class StarnetServerFilesTests : IDisposable
{
    private const string Dummy = "dummy-value-not-a-secret";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "starnet-files-test-" + Guid.NewGuid().ToString("N"));
    private readonly string _app;
    private readonly Guid _avatar = Guid.NewGuid();
    private readonly OAPPManager _manager;
    private readonly Dictionary<Guid, IHolon> _holons = new();
    private IOASISStorageProvider _provider = null!;
    private OASISDNA _dna = null!;

    public StarnetServerFilesTests()
    {
        _app = Path.Combine(_root, "app");
        Directory.CreateDirectory(_app);
        File.WriteAllText(Path.Combine(_app, "OASIS_DNA.json"), Dummy);
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", Path.Combine(_root, "store"));
        _manager = Manager();
        ServerFiles.UseServerMode(Path.Combine(_root, "server"));
    }

    public void Dispose()
    {
        ServerFiles.UseLocalMode();
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", null);
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public async Task APackageNeverContainsTheServersOwnFiles()
    {
        var created = await _manager.CreateAsync(_avatar, "brick", "d", OAPPType.GeneratedCodeOnly, _app);
        Assert.False(created.IsError, created.Message);
        var published = await _manager.PublishByIdAsync(_avatar, created.Result.Id, _app, "", Path.Combine(_root, "out"), false, true, true, false);
        Assert.False(published.IsError, published.Message);
        var package = await _manager.DownloadPackageAsync(_avatar, created.Result.Id);
        Assert.False(package.IsError, package.Message);
        using var zip = new ZipArchive(new MemoryStream(package.Result.Content));
        Assert.Contains(zip.Entries, entry => entry.Name == "OAPPDNA.json");
        Assert.DoesNotContain(zip.Entries, entry => new StreamReader(entry.Open()).ReadToEnd().Contains(Dummy));
        Assert.Equal(new[] { "OASIS_DNA.json" }, Directory.GetFileSystemEntries(_app).Select(Path.GetFileName));
    }

    [Fact]
    public async Task DeletingNeverRemovesAFolderTheServerDidNotMake()
    {
        var created = await _manager.CreateAsync(_avatar, "brick", "d", OAPPType.GeneratedCodeOnly, _app);
        Assert.False(created.IsError, created.Message);
        created.Result.STARNETDNA.SourcePath = _app;
        await _manager.DeleteAsync(_avatar, created.Result.Id, 0);
        Assert.True(File.Exists(Path.Combine(_app, "OASIS_DNA.json")), "The folder named by the caller was deleted.");
    }

    [Fact]
    public async Task PublishingFromAFolderNamedByTheCallerIsRefused()
    {
        ServerFiles.UseLocalMode();
        var created = await _manager.CreateAsync(_avatar, "brick", "d", OAPPType.GeneratedCodeOnly, _app);
        ServerFiles.UseServerMode(Path.Combine(_root, "server"));
        var published = await _manager.PublishAsync(_avatar, _app, "", Path.Combine(_root, "out"), false, true, true, false);
        Assert.True(published.IsError);
        Assert.False(Directory.Exists(Path.Combine(_root, "out")));
        Assert.Null((await _manager.DownloadPackageAsync(_avatar, created.Result.Id)).Result);
    }

    [Theory]
    [InlineData("../../../../escaped")]
    [InlineData("..")]
    public async Task AnAuthorsVersionCannotMoveThePackageOutOfTheStore(string version)
    {
        var created = await _manager.CreateAsync(_avatar, "brick", "d", OAPPType.GeneratedCodeOnly, null);
        created.Result.STARNETDNA.Version = version;
        var path = (string)typeof(OAPPManager).GetMethod("LocalPackagePath", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.FlattenHierarchy)!
            .Invoke(_manager, new object[] { created.Result.STARNETDNA })!;
        Assert.StartsWith(Path.Combine(_root, "store", "oapp", created.Result.Id.ToString("N")) + Path.DirectorySeparatorChar, Path.GetFullPath(path));
    }

    [Theory]
    [InlineData(false)] // The STAR CLI, on the user's own machine.
    [InlineData(true)]
    public async Task AStoredStartCommandRunsOnlyOnTheUsersOwnMachine(bool server)
    {
        if (!server) ServerFiles.UseLocalMode();
        var id = Guid.NewGuid();
        var runtime = new NextGenSoftware.OASIS.API.ONODE.Core.Holons.InstalledRuntime { Id = Guid.NewGuid(), Name = "r", StartCommand = "whoami" };
        runtime.MetaData = new() { ["STARNETHolonId"] = id.ToString(), ["VersionSequence"] = "0", ["StartCommand"] = "whoami", ["Active"] = "1" };
        _holons[runtime.Id] = runtime;
        var result = await new RuntimeManager(_provider, Guid.NewGuid(), new STARDNA(), _dna).StartAsync(Guid.NewGuid(), id);
        Assert.True(server == result.IsError, result.Message);
        if (server) Assert.Contains("does not start programs", result.Message);
    }

    [Fact]
    public void OnlyTheServersOwnRandomFoldersCanBeUsed()
    {
        var mine = ServerFiles.TempFolder();
        Assert.True(ServerFiles.CanUse(mine));
        Assert.True(ServerFiles.CanUse(Path.Combine(mine, "a", "b.txt")));
        var server = Path.Combine(_root, "server");
        foreach (var path in new[] { null, "", "app", "..", server, Path.Combine(server, "other"), Path.Combine(mine, "..", "..", "app"), server + "-other", _app, Path.GetPathRoot(_root) })
            Assert.False(ServerFiles.CanUse(path!), path);
        ServerFiles.UseLocalMode();
        Assert.True(ServerFiles.CanUse(_app));
    }

    [Fact]
    public void ASymlinkLeafCannotPointOutsideTheRoot()
    {
        var outside = Path.Combine(_root, "outside.txt");
        File.WriteAllText(outside, Dummy);
        Assert.False(ServerFiles.CanUse(outside)); // the real outside path is refused
        var link = Path.Combine(ServerFiles.TempFolder(), "link.txt");
        try { File.CreateSymbolicLink(link, outside); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; } // host grants no symlink privilege
        Assert.False(ServerFiles.CanUse(link), "a symlink that resolves outside the root must be refused");
    }

    [Fact]
    public void StartupClearsThisHostsOwnLeftovers()
    {
        var host = Path.Combine(_root, "host");
        ServerFiles.UseServerMode(host);
        var leftover = Path.Combine(ServerFiles.TempFolder(), "crash.txt");
        File.WriteAllText(leftover, "x");
        Assert.True(File.Exists(leftover));
        ServerFiles.UseServerMode(host); // a restart of the same host
        Assert.False(File.Exists(leftover));
        Assert.False(Directory.Exists(Path.GetDirectoryName(leftover)!));
    }

    [Fact]
    public void ServerModeRefusesARootInsideTheDataPathAndDeletesNothing()
    {
        // The fixture points STARNET_PACKAGE_STORE at _root/store.
        var store = Path.Combine(_root, "store");
        var rootInStore = Path.Combine(store, "oasis-server");
        var existingPackage = Path.Combine(rootInStore, "keep.oapp");
        Directory.CreateDirectory(rootInStore);
        File.WriteAllText(existingPackage, "a package the live container is still serving");
        ServerFiles.UseLocalMode();
        Assert.Throws<InvalidOperationException>(() => ServerFiles.UseServerMode(rootInStore));
        Assert.True(File.Exists(existingPackage), "a root inside the data path must not be emptied");
        Assert.False(ServerFiles.IsServer);
    }

    private OAPPManager Manager()
    {
        var holons = _holons;
        OASISResult<IHolon> Save(IHolon holon) { holons[holon.Id] = holon; return new(holon) { IsSaved = true }; }
        OASISResult<IEnumerable<IHolon>> Find(Func<IHolon, bool> match, HolonType type) => new(holons.Values
            .Where(h => (type == HolonType.All || h.HolonType == type) && match(h)).ToList()) { IsLoaded = true };
        static bool Has(IHolon h, string key, string value) => h.MetaData.TryGetValue(key, out var v) && v?.ToString() == value;
        var avatar = new OASISResult<IAvatar>(new Avatar { Id = _avatar, Username = "author", Email = "author@example.org",
            AvatarType = new EnumValue<AvatarType>(AvatarType.User) }) { IsLoaded = true };

        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(avatar);
        provider.Setup(p => p.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync((IHolon h, bool _, bool _, int _, bool _, bool _) => Save(h));
        provider.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool _, bool _, int _, bool _, bool _, int _) => new OASISResult<IHolon>(holons.GetValueOrDefault(id)) { IsLoaded = holons.ContainsKey(id) });
        provider.Setup(p => p.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid parent, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => h.ParentHolonId == parent, type));
        provider.Setup(p => p.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((string key, string value, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => Has(h, key, value), type));
        provider.Setup(p => p.LoadHolonsByMetaDataAsync(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Dictionary<string, string> pairs, MetaKeyValuePairMatchMode _, HolonType type, bool _, bool _, int _, int _, bool _, bool _, int _) => Find(h => pairs.All(p => Has(h, p.Key, p.Value)), type));

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        var routing = ProviderManager.Instance;
        routing.OASISDNA = dna;
        routing.IsAutoFailOverEnabled = routing.IsAutoReplicationEnabled = routing.IsAutoLoadBalanceEnabled = false;
        routing.UnRegisterProvider(ProviderType.MongoDBOASIS);
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        typeof(AvatarManager).GetField("_instance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, null);
        (_provider, _dna) = (provider.Object, dna);
        return new OAPPManager(provider.Object, _avatar, new STARDNA(), dna);
    }
}
