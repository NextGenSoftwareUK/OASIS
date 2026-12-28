using System.Reflection;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers.Base;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Objects;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.STAR.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>
/// Holons sent inside a STARNET record, against real stores (SQLite, and MongoDB on the throwaway local server in
/// OASIS_TEST_MONGODB_URI): the caller's own and new ones are saved, one of another avatar refuses the whole call.
/// </summary>
public sealed class StarnetNestedHolonTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("oasis-nested-");
    private readonly Guid _caller = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly OASISDNA _dna = new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 30, ProviderMethodCallTimeOutSeconds = 30 }
        }
    };
    private OASISStorageProviderBase _store = null!;

    private async Task StartAsync(bool mongo)
    {
        ServerFiles.UseLocalMode();
        ProviderManager.Instance.OASISDNA = _dna;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        ProviderManager.Instance.DefaultGlobalStorageProvider = null;
        ProviderManager.Instance.OverrideProviderType = false;
        if (mongo)
        {
            var uri = Environment.GetEnvironmentVariable("OASIS_TEST_MONGODB_URI") ?? "mongodb://127.0.0.1:27017";
            new Uri(uri).Host.Should().Be("127.0.0.1", "these cases only ever write to a throwaway local server");
            _store = new MongoDBOASIS(uri, "OASISAPI_DEV");
        }
        else
            _store = new SQLLiteDBOASIS($"Data Source={Path.Combine(_directory.FullName, "nested.db")};Pooling=False");

        var current = await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(_store);
        current.IsError.Should().BeFalse(current.Message);
        typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, new AvatarManager(_store, _dna));

        foreach (var id in new[] { _other, _caller })
        {
            OASISRequestContext.CurrentAvatarId = id;
            var saved = await AvatarManager.Instance.SaveAvatarAsync(new Avatar { Id = id, Username = "u" + id.ToString("N"), Email = id.ToString("N") + "@example.test", Password = "made-up-test-password" });
            saved.IsError.Should().BeFalse(saved.Message);
        }
    }

    private STARHolonManager Holons => new(_store, _caller, new STARDNA(), _dna);
    private QuestManager Quests => new(_store, _caller, new STARDNA(), _dna);

    private async Task<IHolon> LoadAsync(Guid id) =>
        (await new HolonManager(_store, _dna).LoadHolonAsync(id, loadChildren: false, allowMissing: true)).Result;

    private async Task<Guid> SeedAsync(Guid owner, string name)
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
        OASISRequestContext.CurrentAvatarId = owner;
        var saved = await new HolonManager(_store, _dna).SaveHolonAsync(holon, owner);
        saved.IsError.Should().BeFalse(saved.Message);
        OASISRequestContext.CurrentAvatarId = _caller;
        return holon.Id;
    }

    private async Task<OASISResult<STARHolon>> CreateAsync(STARHolon body, bool synchronous = false)
    {
        var type = (STARHolonType)Enum.GetValues(typeof(STARHolonType)).GetValue(0)!;
        if (synchronous)
            return Holons.Create(_caller, "mine", "", type, string.Empty, newHolon: body, checkIfSourcePathExists: false);
        return await Holons.CreateAsync(_caller, "mine", "", type, string.Empty,
            new STARNETCreateOptions<STARHolon, STARNETDNA> { STARNETHolon = body, CheckIfSourcePathExists = false });
    }

    private Task<OASISResult<Quest>> CreateQuestAsync(Quest body) =>
        Quests.CreateAsync(_caller, "quest", "", QuestType.MainQuest, string.Empty,
            new STARNETCreateOptions<Quest, STARNETDNA> { STARNETHolon = body, CheckIfSourcePathExists = false });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ANewAndAnOwnChildAreSavedAsTheCallers(bool mongo, bool synchronous)
    {
        await StartAsync(mongo);
        var own = await SeedAsync(_caller, "my child");
        var parentBefore = (await LoadAsync(own)).ParentHolonId;
        var added = new Holon { Name = "new child", CreatedByAvatarId = _other };

        var created = await CreateAsync(new STARHolon { Name = "mine", Children = new List<IHolon> { added, new Holon { Id = own } } }, synchronous);

        created.IsError.Should().BeFalse(created.Message);
        var stored = await LoadAsync(added.Id);
        stored.CreatedByAvatarId.Should().Be(_caller);
        stored.ParentHolonId.Should().Be(created.Result.Id);
        var kept = await LoadAsync(own);
        kept.Name.Should().Be("my child", "an empty value in a stale copy blanks nothing");
        kept.ParentHolonId.Should().Be(parentBefore);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AnotherAvatarsIdInChildrenRefusesTheCreateAndWritesNothing(bool mongo, bool synchronous)
    {
        await StartAsync(mongo);
        var theirs = await SeedAsync(_other, "private");
        var first = new Holon { Id = Guid.NewGuid(), Name = "written first" };

        var created = await CreateAsync(new STARHolon { Name = "mine", Children = new List<IHolon> { first, new Holon { Id = theirs, Name = "replaced" } } }, synchronous);

        created.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, created.Message);
        created.Message.Should().Contain(theirs.ToString());
        (await LoadAsync(first.Id)).Should().BeNull();
        (await LoadAsync(theirs)).Name.Should().Be("private");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherAvatarsIdTwoLevelsDownRefusesTheCreate(bool mongo)
    {
        await StartAsync(mongo);
        var theirs = await SeedAsync(_other, "private");
        var middle = new Holon { Id = Guid.NewGuid(), Name = "middle", Children = new List<IHolon> { new Holon { Id = theirs, Name = "replaced" } } };

        var created = await CreateAsync(new STARHolon { Name = "mine", Children = new List<IHolon> { middle } });

        created.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, created.Message);
        (await LoadAsync(middle.Id)).Should().BeNull();
        (await LoadAsync(theirs)).Name.Should().Be("private");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASubQuestIsSavedAndReloadedAndAnotherAvatarsIsRefused(bool mongo)
    {
        await StartAsync(mongo);
        var theirs = await SeedAsync(_other, "private");

        var refused = await CreateQuestAsync(new Quest { Name = "mine", Quests = new List<IQuest> { new Quest { Id = theirs, Name = "replaced" } } });
        refused.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, refused.Message);
        (await LoadAsync(theirs)).Name.Should().Be("private");

        var created = await CreateQuestAsync(new Quest { Name = "mine", Quests = new List<IQuest> { new Quest { Name = "step one" } } });
        created.IsError.Should().BeFalse(created.Message);
        var loaded = await Quests.LoadAsync(_caller, created.Result.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Quests.Should().ContainSingle().Which.CreatedByAvatarId.Should().Be(_caller);

        // An update that sends no list, or an empty one, leaves the stored list alone.
        loaded.Result.Quests = new List<IQuest>();
        var updated = await Quests.UpdateAsync(_caller, loaded.Result);
        updated.IsError.Should().BeFalse(updated.Message);
        (await Quests.LoadAsync(_caller, created.Result.Id)).Result.Quests.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AnUpdateNamingAnotherAvatarsHolonChangesNothing(bool mongo, bool synchronous)
    {
        await StartAsync(mongo);
        var theirs = await SeedAsync(_other, "private");
        var id = (await CreateAsync(new STARHolon { Name = "mine" })).Result.Id;
        var body = (await Holons.LoadAsync(_caller, id)).Result;
        body.Name = "renamed";
        body.Children = new List<IHolon> { new Holon { Id = theirs, Name = "replaced" } };

        var updated = synchronous ? Holons.Update(_caller, body) : await Holons.UpdateAsync(_caller, body);

        updated.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, updated.Message);
        (await LoadAsync(theirs)).Name.Should().Be("private");
        (await Holons.LoadAsync(_caller, id)).Result.Name.Should().Be("mine");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProtectedValuesOnANestedRecordAreDropped(bool mongo)
    {
        await StartAsync(mongo);
        var child = new STARHolon { Name = "child" };
        child.MetaData["CreatedByAvatarId"] = _other.ToString();
        child.MetaData["STARNETDNA"] = "{}";
        child.MetaData["colour"] = "green";

        var created = await CreateAsync(new STARHolon { Name = "mine", Children = new List<IHolon> { child } });

        created.IsError.Should().BeFalse(created.Message);
        var stored = await LoadAsync(child.Id);
        stored.CreatedByAvatarId.Should().Be(_caller);
        stored.MetaData.Should().ContainKey("colour");
        stored.MetaData.GetValueOrDefault("CreatedByAvatarId")?.ToString().Should().NotBe(_other.ToString());
    }

    public void Dispose()
    {
        typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
        OASISRequestContext.CurrentAvatarId = Guid.Empty;
        _store?.DeActivateProvider();
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        _directory.Delete(recursive: true);
    }
}
