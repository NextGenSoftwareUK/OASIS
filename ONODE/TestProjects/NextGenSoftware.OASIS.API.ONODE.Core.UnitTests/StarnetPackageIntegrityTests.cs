using System.IO.Compression;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.Core.Enums.STARNETHolon;
using NextGenSoftware.OASIS.API.ONODE.Core.Events.STARNETHolon;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers.Base;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// Published packages are recorded with the SHA-256 of their bytes, kept in the cloud store under their immutable id,
/// version and hash (never a name the author chose), never replaced there, and checked against the recorded hash before
/// any download or install uses them.
/// </summary>
[Collection("OASIS singletons")]
public sealed class StarnetPackageIntegrityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "starnet-integrity-test-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _avatar = Guid.NewGuid();
    private readonly Dictionary<Guid, IHolon> _holons = new();
    private readonly OAPPManager _manager;
    private readonly LocalFolderPackageStore _cloud;

    public StarnetPackageIntegrityTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", null);
        ServerFiles.UseLocalMode(); // the STAR CLI on the user's own machine
        _manager = StarnetTestManagers.OAPPManager(_avatar, _holons, out _, out _);
        _cloud = new LocalFolderPackageStore(At("cloud"));
        _manager.PackageCloudStore = _cloud;
    }

    public void Dispose()
    {
        ServerFiles.ResetToDefault();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string At(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    private static string Sha256(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();

    private async Task<OAPP> PublishAsync(OAPPManager manager, Guid avatar, string name, string? source = null, bool sync = false)
    {
        source ??= At("src", Guid.NewGuid().ToString("N"));
        if (!Directory.Exists(source))
        {
            var created = await manager.CreateAsync(avatar, name, "d", OAPPType.GeneratedCodeOnly, source);
            Assert.False(created.IsError, created.Message);
        }
        File.WriteAllText(Path.Combine(source, "app.txt"), "the package's own file " + Guid.NewGuid());
        string publishTo = At("pub", Guid.NewGuid().ToString("N"));
        var published = sync ? manager.Publish(avatar, source, "", publishTo, false, true, true, true, binaryProviderType: ProviderType.None)
                             : await manager.PublishAsync(avatar, source, "", publishTo, false, true, true, true, binaryProviderType: ProviderType.None);
        Assert.False(published.IsError, published.Message);
        return published.Result;
    }

    // ── File names and paths ───────────────────────────────────────────────

    [Theory]
    [InlineData("../../victim")]
    [InlineData("..\\..\\victim")]
    [InlineData("/etc/cron.d/job")]
    [InlineData("C:\\Windows\\System32")]
    [InlineData("C:relative")]
    [InlineData("\\\\server\\share\\x")]
    [InlineData("a\u0001b\tc")]
    [InlineData("name. . ")]
    public void AnAuthorsNameBecomesOneFileNameInsideTheFolder(string text)
    {
        var name = STARNETPackageFiles.FileName(text);

        Assert.False(name.IsError, name.Message);
        Assert.DoesNotContain('/', name.Result);
        Assert.DoesNotContain('\\', name.Result);
        Assert.DoesNotContain(':', name.Result);
        Assert.DoesNotContain(name.Result, c => char.IsControl(c));
        Assert.False(name.Result.EndsWith('.') || name.Result.EndsWith(' '));
        var inside = STARNETPackageFiles.PathInside(_root, name.Result);
        Assert.False(inside.IsError, inside.Message);
        Assert.Equal(Path.GetFullPath(_root), Path.GetDirectoryName(inside.Result));
    }

    [Theory]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("Com1", "_Com1")]
    [InlineData("LPT9.log", "_LPT9.log")]
    [InlineData("console", "console")]
    [InlineData("brick", "brick")]
    public void ADeviceNameNeverNamesAFile(string text, string expected)
        => Assert.Equal(expected, STARNETPackageFiles.FileName(text).Result);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("...")]
    [InlineData(". .")]
    public void ANameThatIsOnlyDotsOrSpacesIsRefused(string text)
        => Assert.True(STARNETPackageFiles.FileName(text).IsError);

    [Fact]
    public void ANameLongerThanAFileNameCanBeIsRefused()
        => Assert.True(STARNETPackageFiles.FileName(new string('a', STARNETPackageFiles.MaxNameLength + 1)).IsError);

    [Theory]
    [InlineData("..")]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData(".")]
    public void APathThatIsNotDirectlyInsideTheFolderIsRefused(string fileName)
        => Assert.True(STARNETPackageFiles.PathInside(_root, fileName).IsError, fileName);

    [Fact]
    public void ARootedPathIsRefused()
        => Assert.True(STARNETPackageFiles.PathInside(_root, Path.Combine(Path.GetTempPath(), "elsewhere")).IsError);

    // ── Unpacking ──────────────────────────────────────────────────────────

    private string Zip(params string[] entries)
    {
        string zip = At("zips", Guid.NewGuid().ToString("N") + ".zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach (string entry in entries)
            using (var writer = new StreamWriter(archive.CreateEntry(entry).Open()))
                writer.Write("content of " + entry);
        return zip;
    }

    [Theory]
    [InlineData("../escaped.txt")]
    [InlineData("sub/../../escaped.txt")]
    [InlineData("..\\escaped.txt")]
    public void AnArchiveWithAnEntryOutsideItsFolderIsRefusedAndNothingIsWritten(string entry)
    {
        string zip = Zip("ok.txt", entry);
        string destination = At("x", "unpacked");

        var result = STARNETPackageFiles.ExtractInside(zip, destination);

        Assert.True(result.IsError, "an entry that climbs out of the folder was unpacked");
        Assert.False(File.Exists(At("x", "escaped.txt")));
        Assert.False(File.Exists(At("escaped.txt")));
        Assert.False(Directory.Exists(destination), "a refused archive must not leave a half-unpacked folder");
    }

    [Fact]
    public void AnArchiveWithAnAbsoluteEntryIsRefused()
    {
        string outside = At("abs-target.txt");
        string zip = Zip("ok.txt", outside.Replace('\\', '/'));

        var result = STARNETPackageFiles.ExtractInside(zip, At("y", "unpacked"));

        Assert.True(result.IsError);
        Assert.False(File.Exists(outside));
    }

    [Fact]
    public void UnpackingNeverMixesWithAnExistingFolder()
    {
        string destination = At("z");
        Directory.CreateDirectory(destination);

        Assert.True(STARNETPackageFiles.ExtractInside(Zip("ok.txt"), destination).IsError);
    }

    [Fact]
    public void AnArchiveWhoseEntriesStayInsideIsUnpacked()
    {
        var result = STARNETPackageFiles.ExtractInside(Zip("ok.txt", "sub/deeper/file.txt"), At("w"));

        Assert.False(result.IsError, result.Message);
        Assert.Equal("content of sub/deeper/file.txt", File.ReadAllText(At("w", "sub", "deeper", "file.txt")));
    }

    [Fact]
    public void ADependencyNamedToClimbOutStaysInItsDependencyFolder()
    {
        var dependency = new STARNETDependency { Name = Path.Combine("..", "..", "..", "victim"), Version = "1.0.0", InstallMode = DependencyInstallMode.Nested };

        var path = OAPPManager.DependencyInstallPath(At("app"), "Libs", dependency);

        Assert.False(path.IsError, path.Message);
        Assert.Equal(Path.GetFullPath(At("app", "Dependencies", "STARNET", "Libs")), Path.GetDirectoryName(path.Result));
    }

    // ── Publishing ─────────────────────────────────────────────────────────

    [Fact]
    public async Task PublishingRecordsTheSHA256OfThePackageWithThePublishedVersion()
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        string package = published.STARNETDNA.PublishedPath;

        Assert.Equal(Sha256(package), published.STARNETDNA.PackageSHA256);
        var stored = await _manager.LoadAsync(_avatar, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence);
        Assert.Equal(Sha256(package), stored.Result.STARNETDNA.PackageSHA256);

        using var zip = ZipFile.OpenRead(package);
        using var reader = new StreamReader(zip.GetEntry(_manager.STARNETDNAFileName)!.Open());
        Assert.True(string.IsNullOrEmpty((string?)JObject.Parse(reader.ReadToEnd())["PackageSHA256"]), "a package cannot carry its own hash");
    }

    [Fact]
    public async Task TheCloudObjectIsNamedByIdVersionAndHashNotByTheAuthorsName()
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        var dna = published.STARNETDNA;

        string expected = $"{dna.Id:N}_v{dna.VersionSequence}_{dna.PackageSHA256}.{_manager.STARNETHolonFileExtention}";
        Assert.Equal(new[] { expected }, _cloud.Objects(_manager.STARNETHolonGoogleBucket));
        Assert.Equal(dna.PackageSHA256, Sha256(_cloud.PathOf(_manager.STARNETHolonGoogleBucket, expected)));
    }

    [Fact]
    public async Task TwoAuthorsPublishingTheSameNameNeverShareOrReplaceAnObject()
    {
        Guid other = Guid.NewGuid();
        var otherManager = StarnetTestManagers.OAPPManager(other, _holons, out _, out _);
        otherManager.PackageCloudStore = _cloud;

        var mine = await PublishAsync(_manager, _avatar, "brick");
        var theirs = await PublishAsync(otherManager, other, "brick");

        var objects = _cloud.Objects(_manager.STARNETHolonGoogleBucket).ToList();
        Assert.Equal(2, objects.Count);
        Assert.Contains(objects, o => o.StartsWith(mine.STARNETDNA.Id.ToString("N")) && Sha256(_cloud.PathOf(_manager.STARNETHolonGoogleBucket, o)) == mine.STARNETDNA.PackageSHA256);
        Assert.Contains(objects, o => o.StartsWith(theirs.STARNETDNA.Id.ToString("N")) && Sha256(_cloud.PathOf(_manager.STARNETHolonGoogleBucket, o)) == theirs.STARNETDNA.PackageSHA256);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyThePackagesCreatorCanPublishAVersionOfIt(bool sync)
    {
        string source = At("src", "shared");
        await PublishAsync(_manager, _avatar, "brick", source);
        Guid other = Guid.NewGuid();
        var otherManager = StarnetTestManagers.OAPPManager(other, _holons, out _, out _);
        otherManager.PackageCloudStore = _cloud;
        int before = _cloud.Objects(_manager.STARNETHolonGoogleBucket).Count();

        var published = sync ? otherManager.Publish(other, source, "", At("pub", "other"), false, true, true, true, binaryProviderType: ProviderType.None)
                             : await otherManager.PublishAsync(other, source, "", At("pub", "other"), false, true, true, true, binaryProviderType: ProviderType.None);

        Assert.True(published.IsError, "someone other than the creator published a version of the package");
        Assert.Equal(before, _cloud.Objects(_manager.STARNETHolonGoogleBucket).Count());
    }

    /// <summary>The record as a caller of the update API sends it back: a detached copy rebuilt from JSON.</summary>
    private static OAPP DetachedCopy(OAPP record)
    {
        var settings = new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore, TypeNameHandling = TypeNameHandling.None };
        var copy = JsonConvert.DeserializeObject<OAPP>(JsonConvert.SerializeObject(record, settings), settings)!;
        copy.STARNETDNA = JsonConvert.DeserializeObject<STARNETDNA>(JsonConvert.SerializeObject(record.STARNETDNA, settings), settings);
        return copy;
    }

    private void SetSourceVersion(string source, string version)
    {
        string file = Path.Combine(source, _manager.STARNETDNAFileName);
        JObject dna = JObject.Parse(File.ReadAllText(file));
        dna["Version"] = version;
        File.WriteAllText(file, dna.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheAuthorCannotChangeThePublishedHashOfAVersion(bool sync)
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        string recorded = published.STARNETDNA.PackageSHA256;
        var sent = DetachedCopy((await _manager.LoadAsync(_avatar, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence)).Result);
        sent.Description = "edited by the author";
        sent.STARNETDNA.PackageSHA256 = new string('a', 64);

        var updated = sync ? _manager.Update(_avatar, sent) : await _manager.UpdateAsync(_avatar, sent);

        Assert.False(updated.IsError, updated.Message);
        var stored = DetachedCopy((await _manager.LoadAsync(_avatar, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence)).Result);
        Assert.Equal("edited by the author", stored.Description);
        Assert.Equal(recorded, stored.STARNETDNA.PackageSHA256);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondVersionIsPublishedWithTheHashOfItsOwnPackage(bool sync)
    {
        string source = At("src", "versions");
        var first = await PublishAsync(_manager, _avatar, "brick", source, sync);
        string firstHash = first.STARNETDNA.PackageSHA256;
        SetSourceVersion(source, "1.0.1");

        var second = await PublishAsync(_manager, _avatar, "brick", source, sync);

        Assert.Equal(2, second.STARNETDNA.VersionSequence);
        Assert.Equal(Sha256(second.STARNETDNA.PublishedPath), second.STARNETDNA.PackageSHA256);
        Assert.NotEqual(firstHash, second.STARNETDNA.PackageSHA256);
        Assert.Equal(firstHash, (await _manager.LoadAsync(_avatar, first.STARNETDNA.Id, 1)).Result.STARNETDNA.PackageSHA256);
        Assert.Equal(second.STARNETDNA.PackageSHA256, (await _manager.LoadAsync(_avatar, first.STARNETDNA.Id, 2)).Result.STARNETDNA.PackageSHA256);
    }

    // ── Self-contained OAPP packages ───────────────────────────────────────

    /// <summary>Creates an OAPP with an embedded runtime and publishes it with a self-contained package, as the STAR CLI does.</summary>
    private async Task<(STARNETDNA Record, string Package, string SelfContained)> PublishSelfContainedAsync(string launchTarget = "brick.exe")
    {
        string source = At("src", Guid.NewGuid().ToString("N"));
        var created = await _manager.CreateAsync(_avatar, "brick", "d", OAPPType.GeneratedCodeOnly, source);
        Assert.False(created.IsError, created.Message);
        File.WriteAllText(Path.Combine(source, "app.txt"), "the package's own file");
        Directory.CreateDirectory(Path.Combine(source, "Runtimes"));
        File.WriteAllText(Path.Combine(source, "Runtimes", "runtime.txt"), "an embedded runtime");
        string publishTo = At("pub", Guid.NewGuid().ToString("N"));

        var published = await _manager.PublishOAPPAsync(_avatar, source, launchTarget, publishTo, edit: false, registerOnSTARNET: true,
            dotnetPublish: false, generateSource: false, uploadSourceToSTARNET: false, generateBinary: true, generateSelfContainedBinary: true,
            binaryProviderType: ProviderType.None);

        Assert.False(published.IsError, published.Message);
        var record = (await _manager.LoadAsync(_avatar, created.Result.STARNETDNA.Id, 1)).Result;
        return ((STARNETDNA)record.STARNETDNA, Path.Combine(publishTo, "brick_v1.0.0.oapp"), Path.Combine(publishTo, "brick (Self Contained)_v1.0.0.oapp"));
    }

    [Fact]
    public async Task ASelfContainedPackageIsRecordedWithItsVersionAndCanBeInstalled()
    {
        var (record, package, selfContained) = await PublishSelfContainedAsync();

        Assert.Equal(Sha256(package), record.PackageSHA256);
        Assert.Equal(Sha256(selfContained), record.MetaData[OAPPManager.SelfContainedPackageSHA256Key]?.ToString());

        var installed = await _manager.InstallAsync(_avatar, selfContained, At("i"), true, null, false, ProviderType.Default);

        Assert.False(installed.IsError, installed.Message);
        Assert.True(File.Exists(At("i", "brick_v1.0.0", "runtime.txt")), "the self-contained package was not the one installed");
    }

    [Fact]
    public async Task ASelfContainedPackageThatChangedAfterPublishingIsNotInstalled()
    {
        var (_, _, selfContained) = await PublishSelfContainedAsync();
        using (var zip = ZipFile.Open(selfContained, ZipArchiveMode.Update))
        using (var writer = new StreamWriter(zip.CreateEntry("added-later.txt").Open()))
            writer.Write("not what the author published");

        var installed = await _manager.InstallAsync(_avatar, selfContained, At("i"), true, null, false, ProviderType.Default);

        Assert.True(installed.IsError, "a self-contained package that differs from the published one was installed");
        Assert.False(Directory.Exists(At("i", "brick_v1.0.0")));
    }

    [Fact]
    public async Task TheAuthorCannotChangeTheHashOfASelfContainedPackage()
    {
        var (record, _, selfContained) = await PublishSelfContainedAsync();
        var sent = DetachedCopy((await _manager.LoadAsync(_avatar, record.Id, 1)).Result);
        sent.STARNETDNA.MetaData[OAPPManager.SelfContainedPackageSHA256Key] = new string('b', 64);

        Assert.False((await _manager.UpdateAsync(_avatar, sent)).IsError);

        var stored = DetachedCopy((await _manager.LoadAsync(_avatar, record.Id, 1)).Result);
        Assert.Equal(Sha256(selfContained), stored.STARNETDNA.MetaData[OAPPManager.SelfContainedPackageSHA256Key]?.ToString());
    }

    [Fact]
    public async Task AnOAPPIsPublishedWithTheLaunchTargetAndToTheFolderGiven()
    {
        string launchTarget = "launch-" + Guid.NewGuid().ToString("N") + ".exe";

        try
        {
            var (record, package, _) = await PublishSelfContainedAsync(launchTarget);

            Assert.Equal(launchTarget, record.LaunchTarget);
            Assert.True(File.Exists(package), package);
            Assert.False(Directory.Exists(Path.GetFullPath(launchTarget)), "a folder was made from the launch target");
        }
        finally
        {
            if (Directory.Exists(Path.GetFullPath(launchTarget))) Directory.Delete(Path.GetFullPath(launchTarget), true);
        }
    }

    [Fact]
    public void TheCloudStoreRefusesToReplaceAnExistingObject()
    {
        Assert.Equal((long?)0, GoogleCloudSTARNETPackageStore.CreateOnlyOptions().IfGenerationMatch);

        using (var first = new MemoryStream(new byte[] { 1 })) Assert.True(_cloud.CreateObject("b", "o", first).Result);
        using (var second = new MemoryStream(new byte[] { 2 })) Assert.False(_cloud.CreateObject("b", "o", second).Result);
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(_cloud.PathOf("b", "o")));
    }

    // ── Downloading and installing ─────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADownloadIsWrittenOnlyWhenItMatchesThePublishedHash(bool sync)
    {
        var dna = (await PublishAsync(_manager, _avatar, "brick")).STARNETDNA;
        string folder = At("downloads");

        var downloaded = sync ? _manager.Download(_avatar, dna.Id, dna.VersionSequence, folder)
                              : await _manager.DownloadAsync(_avatar, dna.Id, dna.VersionSequence, folder);

        Assert.False(downloaded.IsError, downloaded.Message);
        Assert.Equal(dna.PackageSHA256, Sha256(Path.Combine(folder, "brick_v" + dna.Version + "." + _manager.STARNETHolonFileExtention)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADownloadWhoseBytesChangedInTheStoreIsRefused(bool sync)
    {
        var dna = (await PublishAsync(_manager, _avatar, "brick")).STARNETDNA;
        string stored = _cloud.PathOf(_manager.STARNETHolonGoogleBucket, _cloud.Objects(_manager.STARNETHolonGoogleBucket).Single());
        using (var zip = ZipFile.Open(stored, ZipArchiveMode.Update))
        using (var writer = new StreamWriter(zip.CreateEntry("added-later.txt").Open()))
            writer.Write("not what the author published");
        string folder = At("downloads");

        var downloaded = sync ? _manager.Download(_avatar, dna.Id, dna.VersionSequence, folder)
                              : await _manager.DownloadAsync(_avatar, dna.Id, dna.VersionSequence, folder);

        Assert.True(downloaded.IsError, "a package that differs from the published one was downloaded");
        Assert.False(Directory.Exists(folder) && Directory.EnumerateFiles(folder).Any(), "the changed package reached the download folder");
    }

    [Fact]
    public async Task APackagePublishedBeforeHashesWereRecordedIsNeverInstalledOrServedUnchecked()
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        string package = published.STARNETDNA.PublishedPath;
        // A record from before hashes were kept. No update can clear a recorded hash, so it is written to the store directly.
        var legacy = (OAPP)StarnetTestManagers.Stored(_holons[published.Id]);
        var legacyDNA = legacy.STARNETDNA;
        legacyDNA.PackageSHA256 = null;
        legacy.STARNETDNA = legacyDNA;
        _holons[legacy.Id] = legacy;

        var installed = await _manager.InstallAsync(_avatar, package, At("i"), true, null, false, ProviderType.Default);
        var served = await _manager.DownloadPackageAsync(_avatar, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence);

        Assert.True(installed.IsError);
        Assert.Contains("publish it again", installed.Message);
        Assert.False(Directory.Exists(At("i", "brick_v1.0.0")));
        Assert.True(served.IsError);
        Assert.Contains("publish it again", served.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageFileChangedAfterItWasCheckedIsNotWhatGetsInstalled(bool sync)
    {
        var published = await PublishAsync(_manager, _avatar, "brick");
        string package = At("downloads", "brick_v1.0.0.oapp");
        Directory.CreateDirectory(At("downloads"));
        File.Copy(published.STARNETDNA.PublishedPath, package);
        string planted = At("planted.oapp");
        File.Copy(package, planted);
        using (var zip = ZipFile.Open(planted, ZipArchiveMode.Update))
        using (var writer = new StreamWriter(zip.CreateEntry("planted.txt").Open()))
            writer.Write("never checked against the published hash");

        // Someone with write access to the file swaps it after the check and before it is unpacked.
        void Swap(object sender, STARNETHolonInstallStatusEventArgs e)
        {
            if (e.Status == STARNETHolonInstallStatus.Decompressing)
                File.Copy(planted, package, true);
        }

        _manager.OnInstallStatusChanged += Swap;
        try
        {
            var installed = sync ? _manager.Install(_avatar, package, At("i"), true, null, false, ProviderType.Default)
                                 : await _manager.InstallAsync(_avatar, package, At("i"), true, null, false, ProviderType.Default);

            Assert.False(installed.IsError, installed.Message);
            Assert.True(File.Exists(At("i", "brick_v1.0.0", "app.txt")));
            Assert.False(File.Exists(At("i", "brick_v1.0.0", "planted.txt")), "bytes that were never checked were installed");
        }
        finally
        {
            _manager.OnInstallStatusChanged -= Swap;
        }
    }

    [Fact]
    public async Task AServedPackageIsThePublishedOne()
    {
        var published = await PublishAsync(_manager, _avatar, "brick");

        var served = await _manager.DownloadPackageAsync(_avatar, published.STARNETDNA.Id, published.STARNETDNA.VersionSequence);

        Assert.False(served.IsError, served.Message);
        Assert.Equal(published.STARNETDNA.PackageSHA256, Convert.ToHexString(SHA256.HashData(served.Result.Content)).ToLowerInvariant());
        Assert.Equal("brick_v1.0.0." + _manager.STARNETHolonFileExtention, served.Result.FileName);
    }

    // ── Every process is a server unless it opts out ──────────────────────

    [Fact]
    public void AProcessThatNeverChoseLocalModeKeepsFilesInsideItsOwnFolders()
    {
        ServerFiles.ResetToDefault();

        Assert.True(ServerFiles.IsServer);
        Assert.False(ServerFiles.CanUse(_root));
        string mine = ServerFiles.TempFolder();
        Assert.True(ServerFiles.CanUse(Path.Combine(mine, "file.txt")));
        ServerFiles.RequireServerMode();
    }

    [Fact]
    public void ASharedHostRefusesToStartInLocalMode()
    {
        ServerFiles.UseLocalMode();

        Assert.Throws<InvalidOperationException>(ServerFiles.RequireServerMode);
    }
}
