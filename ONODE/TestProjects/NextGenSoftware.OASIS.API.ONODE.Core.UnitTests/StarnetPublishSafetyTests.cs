using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.Core.Enums.STARNETHolon;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;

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
        var package = (OAPP)_holons[Guid.Parse(packageId!.ToString()!)];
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
}
