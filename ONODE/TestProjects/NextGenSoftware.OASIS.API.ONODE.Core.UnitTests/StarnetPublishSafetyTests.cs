using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.Core.Enums.STARNETHolon;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// Publishing: a package is written to a folder the publisher names, a version that has been downloaded is never rebuilt in
/// place, the sync OAPP publish runs, and the package bytes are saved as their own record that the version links to.
/// </summary>
[Collection("OASIS singletons")]
public sealed class StarnetPublishSafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "starnet-publish-safety-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _avatar = Guid.NewGuid();
    private readonly Dictionary<Guid, IHolon> _holons = new();
    private readonly OAPPManager _manager;

    public StarnetPublishSafetyTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", null);
        ServerFiles.UseLocalMode(); // the STAR CLI on the user's own machine
        _manager = StarnetTestManagers.OAPPManager(_avatar, _holons, out _, out _);
        _manager.PackageCloudStore = new LocalFolderPackageStore(At("cloud"));
    }

    public void Dispose()
    {
        ServerFiles.ResetToDefault();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string At(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    private async Task<string> NewSourceAsync(string name)
    {
        string source = At("src", Guid.NewGuid().ToString("N"));
        var created = await _manager.CreateAsync(_avatar, name, "d", OAPPType.GeneratedCodeOnly, source);
        Assert.False(created.IsError, created.Message);
        File.WriteAllText(Path.Combine(source, "app.txt"), "the package's own file");
        return source;
    }

    private async Task<STARNETDNA> PublishedAsync(string source, bool edit = false, ProviderType binaryProviderType = ProviderType.None, string? publishTo = null, string text = "the package's own file", bool cloud = true)
    {
        File.WriteAllText(Path.Combine(source, "app.txt"), text);
        var published = await _manager.PublishAsync(_avatar, source, "", publishTo ?? At("pub", Guid.NewGuid().ToString("N")), edit, true, true, cloud, binaryProviderType: binaryProviderType);
        Assert.False(published.IsError, published.Message);
        return (STARNETDNA)published.Result.STARNETDNA;
    }

    // ---- an empty publish path --------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APublishWithNoFolderIsRefusedAndWritesNothingBesideTheWorkingFolder(bool sync)
    {
        string source = await NewSourceAsync("emptypath");
        string stray = Path.Combine(Directory.GetCurrentDirectory(), "emptypath_v1.0.0.oapp");
        if (File.Exists(stray)) File.Delete(stray);

        try
        {
            var published = sync ? _manager.Publish(_avatar, source, "", "", false, true, true, false, binaryProviderType: ProviderType.None)
                                 : await _manager.PublishAsync(_avatar, source, "", "", false, true, true, false, binaryProviderType: ProviderType.None);

            Assert.True(published.IsError, "a publish with no folder was accepted");
            Assert.Contains("fullPathToPublishTo", published.Message);
            Assert.False(File.Exists(stray), "the package was written beside the working folder");
        }
        finally
        {
            if (File.Exists(stray)) File.Delete(stray);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOAPPPublishWithNoFolderIsRefused(bool sync)
    {
        string source = await NewSourceAsync("emptyoapp");

        var published = sync ? _manager.PublishOAPP(_avatar, source, "", "", false, true, false, false, false, false, true, binaryProviderType: ProviderType.None)
                             : await _manager.PublishOAPPAsync(_avatar, source, "", "", false, true, false, false, false, false, true, binaryProviderType: ProviderType.None);

        Assert.True(published.IsError);
        Assert.Contains("fullPathToPublishTo", published.Message);
    }

    // ---- rebuilding a version that is out there -------------------------------------------------------------------

    [Fact]
    public async Task AVersionThatWasDownloadedIsNotRebuiltInPlace()
    {
        string source = await NewSourceAsync("brick");
        var first = await PublishedAsync(source);
        string hash = first.PackageSHA256;
        var downloaded = await _manager.DownloadAsync(_avatar, first.Id, first.VersionSequence, At("downloads"));
        Assert.False(downloaded.IsError, downloaded.Message);

        File.WriteAllText(Path.Combine(source, "app.txt"), "changed after it was downloaded");
        var again = await _manager.PublishAsync(_avatar, source, "", At("pub", "again"), true, true, true, false, binaryProviderType: ProviderType.None);

        Assert.True(again.IsError, "a downloaded version was rebuilt in place");
        Assert.Contains("new version", again.Message);
        Assert.Equal(hash, (await _manager.LoadAsync(_avatar, first.Id, first.VersionSequence)).Result.STARNETDNA.PackageSHA256);
    }

    [Fact]
    public async Task AnOAPPVersionThatWasDownloadedIsNotRebuiltInPlace()
    {
        string source = await NewSourceAsync("oappbrick");
        var first = await PublishedAsync(source);
        Assert.False((await _manager.DownloadAsync(_avatar, first.Id, first.VersionSequence, At("downloads"))).IsError);

        var again = await _manager.PublishOAPPAsync(_avatar, source, "", At("pub", "again"), true, true, false, false, false, false, true, binaryProviderType: ProviderType.None);

        Assert.True(again.IsError, "a downloaded OAPP version was rebuilt in place");
        Assert.Contains("new version", again.Message);
    }

    [Fact]
    public async Task AVersionNobodyHasDownloadedCanStillBeRebuiltInPlace()
    {
        string source = await NewSourceAsync("brick");
        var first = await PublishedAsync(source);

        var again = await PublishedAsync(source, edit: true, text: "edited before anyone downloaded it");

        Assert.NotEqual(first.PackageSHA256, again.PackageSHA256);
        Assert.Equal(again.PackageSHA256, (await _manager.LoadAsync(_avatar, first.Id, first.VersionSequence)).Result.STARNETDNA.PackageSHA256);
    }

    // ---- sync OAPP publish ----------------------------------------------------------------------------------------

    [Fact]
    public async Task TheSyncOAPPPublishRunsWithTheTypedDna()
    {
        string source = await NewSourceAsync("syncoapp");
        string publishTo = At("pub", "sync");

        var published = _manager.PublishOAPP(_avatar, source, "", publishTo, false, true, false, false, false, false, true, binaryProviderType: ProviderType.None);

        Assert.False(published.IsError, published.Message);
        Assert.True(File.Exists(Path.Combine(publishTo, "syncoapp_v1.0.0.oapp")));
    }

    // ---- the package record ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APublishCreatesThePackageRecordAndLinksItFromTheVersion(bool sync)
    {
        string source = await NewSourceAsync("linked");
        File.WriteAllText(Path.Combine(source, "app.txt"), "linked package");

        var published = sync ? _manager.Publish(_avatar, source, "", At("pub", "linked"), false, true, true, false, binaryProviderType: ProviderType.MongoDBOASIS)
                             : await _manager.PublishAsync(_avatar, source, "", At("pub", "linked"), false, true, true, false, binaryProviderType: ProviderType.MongoDBOASIS);

        Assert.False(published.IsError, published.Message);
        Assert.False(published.IsWarning, "the package record was not saved: " + string.Join(" | ", published.InnerMessages));
        var dna = (STARNETDNA)published.Result.STARNETDNA;
        Assert.True(dna.MetaData.TryGetValue("PackageHolonId", out var packageId), "the version does not link to its package record");
        var package = _holons[Guid.Parse(packageId!.ToString()!)];
        Assert.Equal(HolonType.Holon, package.HolonType);
        Assert.Equal(File.ReadAllBytes(dna.PublishedPath), Convert.FromBase64String(package.MetaData["data"].ToString()!));
        Assert.Equal(dna.Id.ToString(), package.MetaData["PackageForSTARNETHolonId"].ToString());
        Assert.Equal(nameof(ProviderType.MongoDBOASIS), dna.MetaData["PackageHolonProviderType"].ToString());
    }

    [Fact]
    public async Task APackageStoredOnlyAsItsOwnRecordIsServedAndChecked()
    {
        string source = await NewSourceAsync("served");
        var dna = await PublishedAsync(source, binaryProviderType: ProviderType.MongoDBOASIS, text: "served package", cloud: false);

        var served = await _manager.DownloadPackageAsync(_avatar, dna.Id, dna.VersionSequence);

        Assert.False(served.IsError, served.Message);
        Assert.Equal(File.ReadAllBytes(dna.PublishedPath), served.Result.Content);
    }

    // ---- download and install read the same stored package as DownloadPackage ----------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageStoredOnlyAsItsOwnRecordIsDownloaded(bool sync)
    {
        string source = await NewSourceAsync("fetched");
        var dna = await PublishedAsync(source, binaryProviderType: ProviderType.MongoDBOASIS, text: "fetched package", cloud: false);
        string folder = At("downloads");

        var downloaded = sync ? _manager.Download(_avatar, dna.Id, dna.VersionSequence, folder)
                              : await _manager.DownloadAsync(_avatar, dna.Id, dna.VersionSequence, folder);

        Assert.False(downloaded.IsError, downloaded.Message);
        Assert.Equal(File.ReadAllBytes(dna.PublishedPath), File.ReadAllBytes(Path.Combine(folder, "fetched_v1.0.0.oapp")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageStoredOnlyAsItsOwnRecordIsInstalled(bool sync)
    {
        string source = await NewSourceAsync("installed");
        var dna = await PublishedAsync(source, binaryProviderType: ProviderType.MongoDBOASIS, text: "installed package", cloud: false);

        var installed = sync ? _manager.DownloadAndInstall(_avatar, dna.Id, dna.VersionSequence, At("installs"), At("downloads"))
                             : await _manager.DownloadAndInstallAsync(_avatar, dna.Id, dna.VersionSequence, At("installs"), At("downloads"));

        Assert.False(installed.IsError, installed.Message);
        Assert.Equal("installed package", File.ReadAllText(Path.Combine(installed.Result.InstalledPath, "app.txt")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageRecordWhoseBytesChangedIsNotDownloaded(bool sync)
    {
        string source = await NewSourceAsync("changed");
        var dna = await PublishedAsync(source, binaryProviderType: ProviderType.MongoDBOASIS, text: "published package", cloud: false);
        var package = _holons[Guid.Parse(dna.MetaData["PackageHolonId"]!.ToString()!)];
        package.MetaData["data"] = Convert.ToBase64String(new byte[] { 1, 2, 3 });
        string folder = At("downloads");

        var downloaded = sync ? _manager.Download(_avatar, dna.Id, dna.VersionSequence, folder)
                              : await _manager.DownloadAsync(_avatar, dna.Id, dna.VersionSequence, folder);

        Assert.True(downloaded.IsError, "a package record whose bytes differ from the published package was downloaded");
        Assert.Contains("SHA-256", downloaded.Message);
        Assert.False(Directory.Exists(folder) && Directory.EnumerateFiles(folder).Any(), "the changed package reached the download folder");
    }

    // ---- the package record is not an item, has a size limit, and only the main package is linked ---------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageRecordIsNotListedAsAnItem(bool sync)
    {
        string source = await NewSourceAsync("listed");
        var dna = await PublishedAsync(source, binaryProviderType: ProviderType.MongoDBOASIS, text: "listed package", cloud: false);
        Guid packageId = Guid.Parse(dna.MetaData["PackageHolonId"]!.ToString()!);

        var all = sync ? _manager.LoadAll(_avatar, OAPPType.GeneratedCodeOnly, showAllVersions: true)
                       : await _manager.LoadAllAsync(_avatar, OAPPType.GeneratedCodeOnly, showAllVersions: true);
        var mine = sync ? _manager.LoadAllForAvatar(_avatar, showAllVersions: true) : await _manager.LoadAllForAvatarAsync(_avatar, showAllVersions: true);

        Assert.False(all.IsError, all.Message);
        Assert.False(mine.IsError, mine.Message);
        Assert.Contains(all.Result, h => h.STARNETDNA?.Id == dna.Id);
        Assert.DoesNotContain(all.Result, h => h.Id == packageId);
        Assert.DoesNotContain(mine.Result, h => h.Id == packageId);
    }

    private string RandomFile(string name, int bytes)
    {
        string path = At(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        byte[] data = new byte[bytes];
        new Random(7).NextBytes(data);
        File.WriteAllBytes(path, data);
        return path;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageTooLargeForARecordIsRefusedAtUpload(bool sync)
    {
        string source = await NewSourceAsync("large");
        var dna = await PublishedAsync(source, cloud: false);
        string large = RandomFile("large.oapp", 11 * 1024 * 1024);
        int stored = _holons.Count;

        var uploaded = sync ? _manager.UploadToOASIS(_avatar, dna, large, true, false, ProviderType.MongoDBOASIS)
                            : await _manager.UploadToOASISAsync(_avatar, dna, large, true, false, ProviderType.MongoDBOASIS);

        Assert.True(uploaded.IsError, "a package over the record size limit was stored as a record");
        Assert.Contains("cloud", uploaded.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(stored, _holons.Count);
    }

    /// <summary>A cloud store that is down.</summary>
    private sealed class UnavailableCloudStore : ISTARNETPackageCloudStore
    {
        private static OASISResult<bool> Down() => new() { IsError = true, Message = "the cloud store is unavailable" };
        public Task<OASISResult<bool>> CreateObjectAsync(string bucket, string objectName, Stream content, IProgress<Google.Apis.Upload.IUploadProgress>? progress = null) => Task.FromResult(Down());
        public OASISResult<bool> CreateObject(string bucket, string objectName, Stream content, IProgress<Google.Apis.Upload.IUploadProgress>? progress = null) => Down();
        public Task<OASISResult<bool>> DownloadObjectAsync(string bucket, string objectName, Stream destination, IProgress<Google.Apis.Download.IDownloadProgress>? progress = null) => Task.FromResult(Down());
        public OASISResult<bool> DownloadObject(string bucket, string objectName, Stream destination, IProgress<Google.Apis.Download.IDownloadProgress>? progress = null) => Down();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AVersionWhosePackageReachedNoStoreIsNotShownOnSTARNET(bool sync)
    {
        string source = await NewSourceAsync("nowhere");
        // Random bytes do not compress, so the package is over the record size limit: the record cannot hold it either.
        byte[] large = new byte[11 * 1024 * 1024];
        new Random(11).NextBytes(large);
        File.WriteAllBytes(Path.Combine(source, "large.bin"), large);
        _manager.PackageCloudStore = new UnavailableCloudStore();
        var published = sync ? _manager.Publish(_avatar, source, "", At("pub", "nowhere"), false, true, true, true, binaryProviderType: ProviderType.MongoDBOASIS)
                             : await _manager.PublishAsync(_avatar, source, "", At("pub", "nowhere"), false, true, true, true, binaryProviderType: ProviderType.MongoDBOASIS);

        Assert.False(published.IsError, published.Message);
        var dna = (STARNETDNA)published.Result.STARNETDNA;
        Assert.False(dna.PublishedToCloud);
        Assert.False(dna.PublishedOnSTARNET, "a version whose package is in no store is shown as on STARNET");
        Assert.False(dna.MetaData != null && dna.MetaData.ContainsKey("PackageHolonId"), "the version links to a package record that was not saved");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherPackageOfTheVersionDoesNotReplaceTheMainPackageLink(bool sync)
    {
        string source = await NewSourceAsync("variant");
        var dna = await PublishedAsync(source, binaryProviderType: ProviderType.MongoDBOASIS, text: "main package", cloud: false);
        string mainLink = dna.MetaData["PackageHolonId"]!.ToString()!;
        string variant = RandomFile("variant_selfcontained.oapp", 1024);

        var uploaded = sync ? _manager.UploadToOASIS(_avatar, dna, variant, true, false, ProviderType.MongoDBOASIS)
                            : await _manager.UploadToOASISAsync(_avatar, dna, variant, true, false, ProviderType.MongoDBOASIS);

        Assert.False(uploaded.IsError, uploaded.Message);
        Assert.Equal(mainLink, dna.MetaData["PackageHolonId"]!.ToString());
        Assert.True(dna.MetaData.TryGetValue("PackageHolonId:variant_selfcontained.oapp", out var variantLink), "the other package is not linked");
        Assert.Equal(File.ReadAllBytes(variant), Convert.FromBase64String(_holons[Guid.Parse(variantLink!.ToString()!)].MetaData["data"]!.ToString()!));
    }
}
