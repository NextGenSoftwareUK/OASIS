using System.IO.Compression;
using System.Reflection;
using System.Text;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.STAR.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>Creating, editing and publishing versions of a STARNET item against a real store.</summary>
public sealed class StarnetPublishingTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("oasis-publishing-");
    private readonly string? _packageStore = Environment.GetEnvironmentVariable("STARNET_PACKAGE_STORE");
    private readonly SQLLiteDBOASIS _provider;
    private readonly OASISDNA _dna;
    private readonly Guid _publisher = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private string? _serverFolder; // set by the case that runs as a server, which may only use folders it made itself
    private OASISStorageProviderBase? _main; // the main store, when a case runs on another than SQLite
    private ProviderType MainType => _main == null ? ProviderType.SQLLiteDBOASIS : ProviderType.MongoDBOASIS;
    private string Source => Path.Combine(_serverFolder ?? _directory.FullName, "source");
    private string Published => Path.Combine(_serverFolder ?? _directory.FullName, "published");

    public StarnetPublishingTests()
    {
        // These cases work on folders the test names, as the STAR CLI does; the server cases switch and switch back.
        ServerFiles.UseLocalMode();
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", Path.Combine(_directory.FullName, "packages"));
        _dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 30, ProviderMethodCallTimeOutSeconds = 30 }
            }
        };
        ProviderManager.Instance.OASISDNA = _dna;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        ProviderManager.Instance.DefaultGlobalStorageProvider = null;
        ProviderManager.Instance.OverrideProviderType = false;
        _provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(_directory.FullName, "publishing.db")};Pooling=False");
    }

    // Every case runs on both mapping paths: live uses V2, the tracked DNA copies say Legacy.
    private async Task<STARHolonManager> ManagerAsync(bool hyperDriveV2)
    {
        _dna.OASIS.HyperDriveMode = hyperDriveV2 ? HyperDriveModes.V2 : HyperDriveModes.Legacy;
        var current = await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(_main ?? _provider);
        current.IsError.Should().BeFalse(current.Message);
        // The manager that loads publisher names is a process-wide instance; point it at this test's store.
        typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, new AvatarManager(_main ?? _provider, _dna));

        foreach (var id in new[] { _publisher, _other })
        {
            OASISRequestContext.CurrentAvatarId = id;
            var saved = await AvatarManager.Instance.SaveAvatarAsync(new Avatar { Id = id, Username = "u" + id.ToString("N"), Email = id.ToString("N") + "@example.test", Password = "made-up-test-password" });
            saved.IsError.Should().BeFalse(saved.Message);
        }

        OASISRequestContext.CurrentAvatarId = _publisher;
        return new STARHolonManager(_main ?? _provider, _publisher, new STARDNA(), _dna);
    }

    private async Task<Guid> CreateAsync(STARHolonManager manager)
    {
        var type = Enum.GetValues(typeof(STARHolonType)).GetValue(0)!;
        var created = await manager.CreateAsync(_publisher, "tool", "first", type, Source, providerType: MainType);
        created.IsError.Should().BeFalse(created.Message);
        return created.Result.Id;
    }

    private void WriteSource(string version, string content)
    {
        Directory.CreateDirectory(Source);
        File.WriteAllText(Path.Combine(Source, "content.txt"), content);
        var file = Directory.GetFiles(Source, "*.json").Single();
        var dna = JObject.Parse(File.ReadAllText(file));
        dna["Version"] = version;
        File.WriteAllText(file, dna.ToString());
    }

    private Task<NextGenSoftware.OASIS.Common.OASISResult<STARHolon>> PublishAsync(STARHolonManager manager, Guid avatarId, ProviderType packageProvider = ProviderType.None)
        => manager.PublishAsync(avatarId, Source, "content.txt", Published, uploadToCloud: false,
            providerType: MainType, binaryProviderType: packageProvider);

    private async Task EditAsync(STARHolonManager manager, Guid itemId, string description)
    {
        var item = (await manager.LoadAsync(_publisher, itemId)).Result;
        var dna = (STARNETDNA)item.STARNETDNA;
        dna.Description = description;
        var edited = await manager.EditAsync(_publisher, item, dna);
        edited.IsError.Should().BeFalse(edited.Message);
        edited.Result.STARNETDNA.Description.Should().Be(description);
    }

    private async Task<List<STARHolon>> VersionsAsync(STARHolonManager manager, Guid itemId)
    {
        var versions = await manager.LoadVersionsAsync(itemId);
        versions.IsError.Should().BeFalse(versions.Message);
        return versions.Result.OrderBy(x => x.STARNETDNA.Version).ToList();
    }

    private async Task<string> DownloadedContentAsync(STARHolonManager manager, Guid itemId, STARHolon version)
    {
        var package = await manager.DownloadPackageAsync(_publisher, itemId, version.STARNETDNA.VersionSequence);
        package.IsError.Should().BeFalse(package.Message);
        using var zip = new ZipArchive(new MemoryStream(package.Result.Content), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("content.txt")!.Open(), Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondVersionIsPublishedBesideTheFirst(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);
        await EditAsync(manager, itemId, "edited before release");

        WriteSource("1.0.0", "one");
        var first = await PublishAsync(manager, _publisher);
        first.IsError.Should().BeFalse(first.Message);
        await EditAsync(manager, itemId, "edited between releases");

        WriteSource("1.0.1", "two");
        var second = await PublishAsync(manager, _publisher);
        second.IsError.Should().BeFalse(second.Message);
        second.Result.Id.Should().NotBe(itemId);

        await EditAsync(manager, itemId, "edited after both");
        var versions = await VersionsAsync(manager, itemId);
        versions.Select(x => x.STARNETDNA.Version).Should().Equal("1.0.0", "1.0.1");
        versions[0].Id.Should().Be(itemId);
        (await DownloadedContentAsync(manager, itemId, versions[0])).Should().Be("one");
        (await DownloadedContentAsync(manager, itemId, versions[1])).Should().Be("two");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFirstPublishMayUseAnyVersion(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);

        WriteSource("2.0.0", "two");
        var published = await PublishAsync(manager, _publisher);

        published.IsError.Should().BeFalse(published.Message);
        published.Result.Id.Should().Be(itemId);
        (await VersionsAsync(manager, itemId)).Should().ContainSingle().Which.STARNETDNA.Version.Should().Be("2.0.0");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePlainPublishAlsoAddsAVersion(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);
        WriteSource("2.0.0", "two");
        var first = manager.Publish(_publisher, Source, "content.txt", Published, uploadToCloud: false,
            providerType: ProviderType.SQLLiteDBOASIS, binaryProviderType: ProviderType.None);
        first.IsError.Should().BeFalse(first.Message);
        first.Result.Id.Should().Be(itemId);

        WriteSource("2.0.1", "three");
        var second = manager.Publish(_publisher, Source, "content.txt", Published, uploadToCloud: false,
            providerType: ProviderType.SQLLiteDBOASIS, binaryProviderType: ProviderType.None);

        second.IsError.Should().BeFalse(second.Message);
        (await VersionsAsync(manager, itemId)).Select(x => x.STARNETDNA.Version).Should().Equal("2.0.0", "2.0.1");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProviderCopyThatReadsBackIsListed(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);
        WriteSource("1.0.0", "one");

        var first = await PublishAsync(manager, _publisher, ProviderType.SQLLiteDBOASIS);

        first.IsError.Should().BeFalse(first.Message);
        first.IsWarning.Should().BeFalse(first.Message);
        // The package record must not stop the list of items loading.
        var all = await new HolonManager(_provider, _dna).LoadAllHolonsAsync<STARHolon>(HolonType.STARHolon);
        all.IsError.Should().BeFalse(all.ErrorCode + " " + all.Message);
        all.Result.Should().Contain(x => x.Id == itemId);
        (await manager.LoadAsync(_publisher, itemId)).Result.STARNETDNA.PublishedProviderType.Should().Be("SQLLiteDBOASIS");

        WriteSource("1.0.1", "two");
        var second = await PublishAsync(manager, _publisher, ProviderType.SQLLiteDBOASIS);

        second.IsError.Should().BeFalse(second.Message);
        (await VersionsAsync(manager, itemId)).Select(x => x.STARNETDNA.Version).Should().Equal("1.0.0", "1.0.1");
    }

    // The database itself changes the package bytes as they are written, so the read-back cannot match.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProviderCopyThatCannotBeReadBackIsReportedAndNotListed(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);
        WriteSource("1.0.0", "one");
        DamageStoredPackages();

        var first = await PublishAsync(manager, _publisher, ProviderType.SQLLiteDBOASIS);

        first.IsError.Should().BeFalse(first.Message);
        first.IsWarning.Should().BeTrue(first.Message);
        first.Message.Should().Contain("was not saved to the SQLLiteDBOASIS provider");
        (await manager.LoadAsync(_publisher, itemId)).Result.STARNETDNA.PublishedProviderType.Should().Be("None");
    }

    // The app publisher is a second copy of the publish path, with the same read-back.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAppWhoseProviderCopyCannotBeReadBackRecordsNoProvider(bool hyperDriveV2)
    {
        await ManagerAsync(hyperDriveV2);
        var apps = new OAPPManager(_provider, _publisher, new STARDNA(), _dna);
        var created = await apps.CreateAsync(_publisher, "app", "first", Enum.GetValues(typeof(OAPPType)).GetValue(0)!, Source, providerType: MainType);
        created.IsError.Should().BeFalse(created.Message);
        File.WriteAllText(Path.Combine(Source, "content.txt"), "one");
        DamageStoredPackages();

        var published = await apps.PublishOAPPAsync(_publisher, Source, "content.txt", Published, dotnetPublish: false,
            generateSource: false, uploadToCloud: false, providerType: MainType, binaryProviderType: ProviderType.SQLLiteDBOASIS);

        published.IsError.Should().BeFalse(published.Message);
        published.Message.Should().Contain("was not saved to the SQLLiteDBOASIS provider");
        (await apps.LoadAsync(_publisher, created.Result.Id)).Result.STARNETDNA.PublishedProviderType.Should().Be("None");
    }

    private async Task<(OAPPManager Apps, Guid Id)> AppAsync(bool hyperDriveV2)
    {
        await ManagerAsync(hyperDriveV2);
        var apps = new OAPPManager(_provider, _publisher, new STARDNA(), _dna);
        var created = await apps.CreateAsync(_publisher, "app", "first", Enum.GetValues(typeof(OAPPType)).GetValue(0)!, Source, providerType: MainType);
        created.IsError.Should().BeFalse(created.Message);
        File.WriteAllText(Path.Combine(Source, "content.txt"), "one");
        return (apps, created.Result.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedSelfContainedCopyNamesNoProviderAndKeepsTheMainOne(bool hyperDriveV2)
    {
        var (apps, id) = await AppAsync(hyperDriveV2);
        Directory.CreateDirectory(Path.Combine(Source, "Runtimes"));
        File.WriteAllText(Path.Combine(Source, "Runtimes", "runtime.txt"), "runtime");
        var failover = ProviderManager.Instance.IsAutoFailOverEnabled;
        ProviderManager.Instance.IsAutoFailOverEnabled = false;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.IPFSOASIS);
        try
        {
            var published = await apps.PublishOAPPAsync(_publisher, Source, "content.txt", Published, dotnetPublish: false,
                generateSource: false, generateSelfContainedBinary: true, uploadToCloud: false, providerType: MainType,
                binaryProviderType: ProviderType.SQLLiteDBOASIS, selfContainedBinaryProviderType: ProviderType.IPFSOASIS);

            published.IsError.Should().BeFalse(published.Message);
            published.IsWarning.Should().BeTrue(published.Message);
            var app = (await apps.LoadAsync(_publisher, id)).Result;
            app.STARNETDNA.PublishedProviderType.Should().Be("SQLLiteDBOASIS");
            app.SelfContainedPublishedProviderType.Should().Be(ProviderType.None);
        }
        finally
        {
            ProviderManager.Instance.IsAutoFailOverEnabled = failover;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSynchronousAppPublishRecordsItsProvider(bool hyperDriveV2)
    {
        var (apps, id) = await AppAsync(hyperDriveV2);

        // Off the test's own thread: the synchronous call waits for the asynchronous one.
        var published = await Task.Run(() => apps.PublishOAPP(_publisher, Source, "content.txt", Published, dotnetPublish: false,
            generateSource: false, uploadToCloud: false, providerType: MainType, binaryProviderType: ProviderType.SQLLiteDBOASIS));

        published.IsError.Should().BeFalse(published.Message);
        published.IsWarning.Should().BeFalse(published.Message);
        (await apps.LoadAsync(_publisher, id)).Result.STARNETDNA.PublishedProviderType.Should().Be("SQLLiteDBOASIS");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAppIsBuiltWithDotnetBeforeItIsPackaged(bool itCompiles)
    {
        var (apps, _) = await AppAsync(hyperDriveV2: true);
        File.WriteAllText(Path.Combine(Source, "app.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{Environment.Version.Major}.0</TargetFramework></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(Source, "Program.cs"), itCompiles ? "System.Console.WriteLine(\"made up\");" : "this does not compile");

        var published = await apps.PublishOAPPAsync(_publisher, Source, "content.txt", Published,
            generateSource: false, uploadToCloud: false, providerType: MainType, binaryProviderType: ProviderType.None);

        if (!itCompiles)
        {
            published.IsError.Should().BeTrue();
            published.Message.Should().Contain("dotnet publish exited with code");
            return;
        }

        published.IsError.Should().BeFalse(published.Message);
        using var package = ZipFile.OpenRead(published.Result.STARNETDNA.PublishedPath);
        package.Entries.Select(x => x.Name).Should().Contain("app.dll");
    }

    [Fact]
    public async Task BothSelfContainedPackagesAndTheSourceAreMadeAndTheBuildOutputIsNotLeftBehind()
    {
        var (apps, id) = await AppAsync(hyperDriveV2: true);
        Directory.CreateDirectory(Path.Combine(Source, "Runtimes"));
        File.WriteAllText(Path.Combine(Source, "Runtimes", "runtime.txt"), "runtime");
        File.WriteAllText(Path.Combine(Source, "app.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{Environment.Version.Major}.0</TargetFramework></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(Source, "Program.cs"), "System.Console.WriteLine(\"made up\");");

        var published = await apps.PublishOAPPAsync(_publisher, Source, "content.txt", Published,
            generateSource: true, generateSelfContainedBinary: true, generateSelfContainedFullBinary: true, uploadToCloud: false,
            providerType: MainType, binaryProviderType: ProviderType.None);

        published.IsError.Should().BeFalse(published.Message);
        var app = (await apps.LoadAsync(_publisher, id)).Result;
        app.SelfContainedPublishedPath.Should().NotBe(app.SelfContainedFullPublishedPath);
        new FileInfo(app.SelfContainedPublishedPath).Length.Should().Be(app.SelfContainedFileSize).And.BeGreaterThan(0);
        new FileInfo(app.SelfContainedFullPublishedPath).Length.Should().Be(app.SelfContainedFullFileSize).And.BeGreaterThan(0);
        Directory.Exists(Path.Combine(Source, "dotnetPublished")).Should().BeFalse();
        using (var source = ZipFile.OpenRead(app.SourcePublishedPath))
            source.Entries.Should().NotContain(x => x.FullName.Contains("dotnetPublished") || x.Name == "app.dll");
        var dna = JObject.Parse(File.ReadAllText(Directory.GetFiles(Source, "*DNA.json").Single()));
        ((string?)dna["PublishedPath"]).Should().Be(published.Result.STARNETDNA.PublishedPath);
    }

    private void DamageStoredPackages()
    {
        using var database = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_directory.FullName, "publishing.db")};Pooling=False");
        database.Open();
        foreach (var change in new[] { "INSERT", "UPDATE OF MetaDataJson" })
        {
            using var command = database.CreateCommand();
            command.CommandText = $"CREATE TRIGGER \"damage {change}\" AFTER {change} ON Holon " +
                "WHEN json_extract(NEW.MetaDataJson, '$.data') <> 'AAAA' " +
                "BEGIN UPDATE Holon SET MetaDataJson = json_set(NEW.MetaDataJson, '$.data', 'AAAA') WHERE Id = NEW.Id; END";
            command.ExecuteNonQuery();
        }
    }

    // As the WEB5 API runs it: a server, V2, another store on the failover list and no IPFS node to reach, with
    // the default package provider.
    // With MongoDB as the main store and SQLite behind it, as live has them. MongoDB needs the throwaway local
    // server in OASIS_TEST_MONGODB_URI; fails without it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AServerKeepsThePackageInItsOwnStoreAndAsksNoProviderForACopy(bool mongoIsMain)
    {
        var failover = ProviderManager.Instance.IsAutoFailOverEnabled;
        var failoverList = ProviderManager.Instance.GetProviderAutoFailOverList().ToList();
        ServerFiles.UseServerMode(Path.Combine(_directory.FullName, "server"));
        try
        {
            _serverFolder = ServerFiles.TempFolder();
            if (mongoIsMain)
            {
                var uri = Environment.GetEnvironmentVariable("OASIS_TEST_MONGODB_URI") ?? "mongodb://127.0.0.1:27017";
                new Uri(uri).Host.Should().Be("127.0.0.1", "this case only ever writes to a throwaway local server");
                ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
                _main = new MongoDBOASIS(uri, "OASISAPI_DEV");
                OASISRequestContext.CurrentAvatarId = _publisher;
                var activated = await _main.ActivateProviderAsync();
                activated.IsError.Should().BeFalse(activated.Message);
                ProviderManager.Instance.RegisterProvider(_main);
                (await _provider.ActivateProviderAsync()).IsError.Should().BeFalse();
                ProviderManager.Instance.RegisterProvider(_provider);
            }
            var store = _main ?? _provider;
            var manager = await ManagerAsync(hyperDriveV2: true);
            ProviderManager.Instance.UnRegisterProvider(ProviderType.IPFSOASIS);
            ProviderManager.Instance.IsAutoFailOverEnabled = true;
            ProviderManager.Instance.SetAndReplaceAutoFailOverListForProviders("MongoDBOASIS, SQLLiteDBOASIS, IPFSOASIS");

            var itemId = await CreateAsync(manager);
            foreach (var version in new[] { "1.0.0", "2.0.0" })
                await PublishOnServerAsync(manager, version);

            var versions = await VersionsAsync(manager, itemId);
            versions.Select(x => x.STARNETDNA.Version).Should().Equal("1.0.0", "2.0.0");
            // No provider holds a copy, so none is recorded.
            versions.Select(x => x.STARNETDNA.PublishedProviderType).Should().Equal("None", "None");
            foreach (var version in versions)
            {
                var byId = await new HolonManager(store, _dna).LoadHolonAsync<STARHolon>(version.Id);
                byId.IsError.Should().BeFalse(byId.Message);
                byId.Result.Id.Should().Be(version.Id);
            }

            _serverFolder = ServerFiles.TempFolder();
            var earlyId = await CreateAsync(manager);
            await PublishOnServerAsync(manager, "0.9.0");

            var listed = await manager.LoadAllAsync(_publisher, null);
            listed.IsError.Should().BeFalse(listed.ErrorCode + " " + listed.Message);
            listed.Result.Where(x => x.CreatedByAvatarId == _publisher).Select(x => x.STARNETDNA.Version).Should().BeEquivalentTo("2.0.0", "0.9.0");
            var found = await manager.SearchAsync<STARHolon>(_publisher, "tool");
            found.IsError.Should().BeFalse(found.Message);
            found.Result.Where(x => x.CreatedByAvatarId == _publisher).Select(x => x.STARNETDNA.Version).Should().Contain("2.0.0").And.Contain("0.9.0");
            (await manager.LoadAsync(_publisher, earlyId)).Result.STARNETDNA.PublishedOnSTARNET.Should().BeTrue();
            StoredPackageRecords().Should().Be(0, "a server saves no package record among the items");
            var all = await new HolonManager(store, _dna).LoadAllHolonsAsync<STARHolon>(HolonType.All, providerType: MainType);
            all.IsError.Should().BeFalse(all.ErrorCode + " " + all.Message);
            var mine = all.Result.Where(x => x.CreatedByAvatarId == _publisher).ToList();
            mine.Should().NotBeEmpty("the items themselves are there to be found");
            mine.Should().NotContain(x => x.PublishedSTARNETHolon != null && x.PublishedSTARNETHolon.Length > 0, "nor in the main store");
        }
        finally
        {
            _serverFolder = null;
            _main = null;
            ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
            ProviderManager.Instance.IsAutoFailOverEnabled = failover;
            // The list outlives the test: left naming MongoDB it changes what later cases do.
            ProviderManager.Instance.SetAndReplaceAutoFailOverListForProviders(failoverList);
            ServerFiles.UseLocalMode();
        }
    }

    private async Task PublishOnServerAsync(STARHolonManager manager, string version)
    {
        WriteSource(version, version);
        var published = await PublishAsync(manager, _publisher, ProviderType.IPFSOASIS);
        published.IsError.Should().BeFalse(published.Message);
        published.IsWarning.Should().BeFalse(published.Message);
        published.Result.STARNETDNA.PublishedProviderType.Should().Be("None");
    }

    private long StoredPackageRecords()
    {
        using var database = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(_directory.FullName, "publishing.db")};Pooling=False");
        database.Open();
        using var command = database.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Holon WHERE json_extract(MetaDataJson, '$.data') <> ''";
        return (long)command.ExecuteScalar()!;
    }

    // MongoDB keeps the bytes as bytes. Needs the throwaway local server in OASIS_TEST_MONGODB_URI; fails without it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageSavedToMongoDBReadsBackAndIsListed(bool hyperDriveV2)
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_TEST_MONGODB_URI") ?? "mongodb://127.0.0.1:27017";
        new Uri(uri).Host.Should().Be("127.0.0.1", "this case only ever writes to a throwaway local server");
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        var mongo = new MongoDBOASIS(uri, "OASISAPI_DEV");
        OASISRequestContext.CurrentAvatarId = _publisher;
        var activated = await mongo.ActivateProviderAsync();
        activated.IsError.Should().BeFalse(activated.Message);
        ProviderManager.Instance.RegisterProvider(mongo);
        try
        {
            var manager = await ManagerAsync(hyperDriveV2);
            var itemId = await CreateAsync(manager);
            WriteSource("1.0.0", "one");

            var published = await PublishAsync(manager, _publisher, ProviderType.MongoDBOASIS);
            published.IsError.Should().BeFalse(published.Message);
            published.IsWarning.Should().BeFalse(published.Message);
            (await manager.LoadAsync(_publisher, itemId)).Result.STARNETDNA.PublishedProviderType.Should().Be("MongoDBOASIS");

            // Last: in Legacy, building this manager switches the whole process to MongoDB.
            var all = await new HolonManager(mongo, _dna).LoadAllHolonsAsync<STARHolon>(HolonType.STARHolon, providerType: ProviderType.MongoDBOASIS);
            all.IsError.Should().BeFalse(all.ErrorCode + " " + all.Message);
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithAStoredPackageAndNoCloudTheSecondVersionIsItsOwnRecord(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);
        WriteSource("1.0.0", "one");
        (await PublishAsync(manager, _publisher, ProviderType.SQLLiteDBOASIS)).IsError.Should().BeFalse();

        WriteSource("2.0.0", "two");
        var second = await PublishAsync(manager, _publisher, ProviderType.SQLLiteDBOASIS);

        second.IsError.Should().BeFalse(second.Message);
        second.Result.Id.Should().NotBe(itemId);
        var versions = await VersionsAsync(manager, itemId);
        versions.Select(x => x.STARNETDNA.Version).Should().Equal("1.0.0", "2.0.0");
        versions[0].Id.Should().Be(itemId);
        (await DownloadedContentAsync(manager, itemId, versions[0])).Should().Be("one");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APackageThatCannotBeSavedIsReportedAndTheNextVersionStillKeepsTheFirst(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);
        WriteSource("1.0.0", "one");
        var first = await PublishAsync(manager, _publisher, ProviderType.IPFSOASIS); // not registered here
        first.IsError.Should().BeFalse(first.Message);
        first.IsWarning.Should().BeTrue();
        first.Message.Should().Contain("was not saved");

        WriteSource("1.0.1", "two");
        var second = await PublishAsync(manager, _publisher);

        second.IsError.Should().BeFalse(second.Message);
        (await VersionsAsync(manager, itemId)).Select(x => x.STARNETDNA.Version).Should().Equal("1.0.0", "1.0.1");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherAvatarIsRefusedAtEveryStep(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        var itemId = await CreateAsync(manager);
        WriteSource("1.0.0", "one");
        (await PublishAsync(manager, _publisher)).IsError.Should().BeFalse();
        var stored = (await manager.LoadAsync(_publisher, itemId)).Result;
        OASISRequestContext.CurrentAvatarId = _other;

        var dna = (STARNETDNA)stored.STARNETDNA;
        dna.Description = "taken";
        (await manager.EditAsync(_other, stored, dna)).IsError.Should().BeTrue();
        WriteSource("1.0.1", "theirs");
        (await PublishAsync(manager, _other)).IsError.Should().BeTrue();
        stored.STARNETDNA.Version = "1.0.1";
        (await manager.FininalizePublishAsync(_other, stored, false, ProviderType.SQLLiteDBOASIS)).IsError.Should().BeTrue();

        OASISRequestContext.CurrentAvatarId = _publisher;
        var versions = await VersionsAsync(manager, itemId);
        versions.Should().ContainSingle().Which.STARNETDNA.Description.Should().NotBe("taken");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateStillRefusesARecordWithNoId(bool hyperDriveV2)
    {
        var manager = await ManagerAsync(hyperDriveV2);
        await CreateAsync(manager);

        var updated = await manager.UpdateAsync(_publisher, new STARHolon { Name = "new" });

        updated.IsError.Should().BeTrue();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", _packageStore);
        typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
        OASISRequestContext.CurrentAvatarId = Guid.Empty;
        _provider.DeActivateProvider();
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        _directory.Delete(recursive: true);
    }
}
