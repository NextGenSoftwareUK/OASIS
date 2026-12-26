using System.IO.Compression;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// Installing a package on the user's own machine (the STAR CLI) only ever writes inside the install folder the user
/// chose, names its folder from the published record rather than from text inside the package, replaces only an earlier
/// install of the same package, and refuses a package whose bytes differ from the ones that were published.
/// </summary>
[Collection("OASIS singletons")]
public sealed class StarnetPackageInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "starnet-install-test-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _avatar = Guid.NewGuid();
    private readonly Dictionary<Guid, IHolon> _holons = new();
    private readonly OAPPManager _manager;

    public StarnetPackageInstallTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", null);
        ServerFiles.UseLocalMode(); // the STAR CLI on the user's own machine
        _manager = StarnetTestManagers.OAPPManager(_avatar, _holons, out _, out _);
    }

    public void Dispose()
    {
        ServerFiles.ResetToDefault();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string At(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    /// <summary>Creates an OAPP with this name and publishes it, as its author does with the STAR CLI.</summary>
    private async Task<(Guid Id, string Package)> PublishAsync(string name)
    {
        string source = At("src", Guid.NewGuid().ToString("N"));
        var created = await _manager.CreateAsync(_avatar, name, "d", OAPPType.GeneratedCodeOnly, source);
        Assert.False(created.IsError, created.Message);
        File.WriteAllText(Path.Combine(source, "app.txt"), "the package's own file");
        var published = await _manager.PublishAsync(_avatar, source, "", At("p", "u", "b"), false, true, true, false);
        Assert.False(published.IsError, published.Message);
        string package = published.Result.STARNETDNA.PublishedPath;
        Assert.True(File.Exists(package), package);
        return (created.Result.STARNETDNA.Id, package);
    }

    private static string Canary(string folder)
    {
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "keep.txt");
        File.WriteAllText(file, "the user's own file");
        return file;
    }

    private async Task<OASISResult<InstalledOAPP>> InstallAsync(bool sync, string package, string installRoot)
        => sync ? _manager.Install(_avatar, package, installRoot, true, null, false, ProviderType.Default)
                : await _manager.InstallAsync(_avatar, package, installRoot, true, null, false, ProviderType.Default);

    private void RewriteDNA(string package, Action<JObject> change)
    {
        using var zip = ZipFile.Open(package, ZipArchiveMode.Update);
        var entry = zip.GetEntry(_manager.STARNETDNAFileName)!;
        JObject dna;
        using (var reader = new StreamReader(entry.Open())) dna = JObject.Parse(reader.ReadToEnd());
        change(dna);
        entry.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(_manager.STARNETDNAFileName).Open());
        writer.Write(dna.ToString());
    }

    private void AssertInstalledInside(OASISResult<InstalledOAPP> installed, string installRoot)
    {
        Assert.False(installed.IsError, installed.Message);
        string folder = Path.GetFullPath(installed.Result.InstalledPath);
        Assert.Equal(Path.GetFullPath(installRoot), Path.GetDirectoryName(folder));
        Assert.True(File.Exists(Path.Combine(folder, "app.txt")), "the package was not installed in its own folder");
    }

    // A normal avatar installing an item somebody else published: the install counter is raised on the author's record,
    // and nothing else on that record changes.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherAvatarInstallingAPublishedItemRaisesOnlyItsInstallCounter(bool sync)
    {
        var (id, package) = await PublishAsync("shared-item");
        var stranger = Guid.NewGuid();
        var strangerManager = StarnetTestManagers.OAPPManager(stranger, _holons, out _, out _);
        var before = Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(_holons[id].MetaData));
        string installRoot = At("i", "stranger");

        var installed = sync
            ? strangerManager.Install(stranger, package, installRoot, true, null, false, ProviderType.Default)
            : await strangerManager.InstallAsync(stranger, package, installRoot, true, null, false, ProviderType.Default);

        AssertInstalledInside(installed, installRoot);
        var stored = _holons[id];
        Assert.Equal(_avatar, stored.CreatedByAvatarId);
        var dnaBefore = JObject.Parse((string)before[strangerManager.STARNETDNAJSONName]!);
        var dnaAfter = JObject.Parse((string)stored.MetaData[strangerManager.STARNETDNAJSONName]);
        Assert.Equal((int?)dnaBefore["Installs"] + 1, (int?)dnaAfter["Installs"]);
        dnaBefore.Remove("Installs"); dnaAfter.Remove("Installs");
        Assert.True(JToken.DeepEquals(dnaBefore, dnaAfter), "the install changed more than its counter");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANameThatClimbsOutOfTheInstallFolderStaysInsideIt(bool sync)
    {
        var (_, package) = await PublishAsync(Path.Combine("..", "..", "victim"));
        string canary = Canary(At("i", "victim_v1.0.0"));

        var installed = await InstallAsync(sync, package, At("i", "n", "s"));

        Assert.True(File.Exists(canary), "a folder outside the install folder was deleted");
        AssertInstalledInside(installed, At("i", "n", "s"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARootedNameStaysInsideTheInstallFolder(bool sync)
    {
        var (_, package) = await PublishAsync(At("abs", "victim"));
        string canary = Canary(At("abs", "victim_v1.0.0"));

        var installed = await InstallAsync(sync, package, At("i", "n", "s"));

        Assert.True(File.Exists(canary), "the folder a rooted name points at was deleted");
        AssertInstalledInside(installed, At("i", "n", "s"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageWhoseDNANameWasRewrittenIsRefused(bool sync)
    {
        var (_, package) = await PublishAsync("brick");
        RewriteDNA(package, dna => dna["Name"] = Path.Combine("..", "..", "victim"));
        string canary = Canary(At("i", "victim_v1.0.0"));

        var installed = await InstallAsync(sync, package, At("i", "n", "s"));

        Assert.True(installed.IsError, "a package that differs from the published one was installed");
        Assert.True(File.Exists(canary), "a folder outside the install folder was deleted");
        Assert.False(Directory.Exists(At("i", "n", "s", "brick_v1.0.0")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageWhoseDNAVersionWasRewrittenIsRefused(bool sync)
    {
        var (_, package) = await PublishAsync("brick");
        RewriteDNA(package, dna => dna["Version"] = Path.Combine("1", "..", "..", "..", "victim"));
        string canary = Canary(At("i", "victim"));

        var installed = await InstallAsync(sync, package, At("i", "n", "s"));

        Assert.True(installed.IsError, "a package whose version was rewritten was installed");
        Assert.True(File.Exists(canary), "a folder outside the install folder was deleted");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFolderThatIsNotAnEarlierInstallOfThePackageIsNeverDeleted(bool sync)
    {
        var (_, package) = await PublishAsync("brick");
        string canary = Canary(At("i", "n", "s", "brick_v1.0.0"));

        var installed = await InstallAsync(sync, package, At("i", "n", "s"));

        Assert.True(installed.IsError, "the install replaced a folder it did not create");
        Assert.True(File.Exists(canary), "the user's folder was deleted");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageWhoseBytesChangedAfterPublishingIsRefused(bool sync)
    {
        var (_, package) = await PublishAsync("brick");
        using (var zip = ZipFile.Open(package, ZipArchiveMode.Update))
        using (var writer = new StreamWriter(zip.CreateEntry("added-later.txt").Open()))
            writer.Write("not what the author published");

        var installed = await InstallAsync(sync, package, At("i", "n", "s"));

        Assert.True(installed.IsError, "a package that differs from the published one was installed");
        Assert.False(Directory.Exists(At("i", "n", "s", "brick_v1.0.0")), "the changed package was unpacked");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReinstallingReplacesTheEarlierInstallOfTheSamePackage(bool sync)
    {
        var (_, package) = await PublishAsync("brick");
        var first = await InstallAsync(sync, package, At("i", "n", "s"));
        AssertInstalledInside(first, At("i", "n", "s"));
        File.WriteAllText(Path.Combine(first.Result.InstalledPath, "left-over.txt"), "from the first install");

        var second = await InstallAsync(sync, package, At("i", "n", "s"));

        AssertInstalledInside(second, At("i", "n", "s"));
        Assert.False(File.Exists(Path.Combine(second.Result.InstalledPath, "left-over.txt")));
    }
}
