using FluentAssertions;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>Members a record class declares over the holon's survive save, load, change and save on real stores. MongoDB must be running locally
/// (OASIS_TEST_MONGODB_URI, default mongodb://127.0.0.1:27017); without it these cases fail.</summary>
[Collection("ProviderManager")]
public sealed class HiddenMemberTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("oasis-lists-");
    private readonly Guid _avatar = Guid.NewGuid();
    private IOASISStorageProvider? _provider;
    private OASISDNA _dna = null!;

    public static TheoryData<bool, bool> Stores => new() { { false, false }, { false, true }, { true, false }, { true, true } };

    private async Task<HolonManager> HolonsAsync(bool mongo, bool hyperDriveV2)
    {
        _dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = hyperDriveV2 ? HyperDriveModes.V2 : HyperDriveModes.Legacy,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 30, ProviderMethodCallTimeOutSeconds = 30 }
            }
        };
        ProviderManager.Instance.OASISDNA = _dna;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        ProviderManager.Instance.DefaultGlobalStorageProvider = null;
        ProviderManager.Instance.OverrideProviderType = false;

        if (mongo)
        {
            var uri = Environment.GetEnvironmentVariable("OASIS_TEST_MONGODB_URI") ?? "mongodb://127.0.0.1:27017";
            new Uri(uri).Host.Should().Be("127.0.0.1", "these cases only ever write to a throwaway local server");
            _provider = new MongoDBOASIS(uri, "OASISAPI_DEV");
        }
        else
            _provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(_directory.FullName, "lists.db")};Pooling=False") { IsVersionControlEnabled = true };

        OASISRequestContext.CurrentAvatarId = _avatar;
        var activated = await _provider.ActivateProviderAsync();
        activated.IsError.Should().BeFalse(activated.Message);
        ProviderManager.Instance.RegisterProvider(_provider);
        var selected = await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(_provider.ProviderType.Value);
        selected.IsError.Should().BeFalse(selected.Message);
        return new HolonManager(_provider, _dna);
    }

    private async Task SaveLoadChangeSave<T>(bool mongo, bool hyperDriveV2, T holon, Action<T> change, Action<T, T> same)
        where T : IHolon, new()
    {
        var holons = await HolonsAsync(mongo, hyperDriveV2);
        holon.Id = Guid.NewGuid();
        holon.Name = "lists";
        holon.CreatedByAvatarId = _avatar;

        var saved = await holons.SaveHolonAsync<T>(holon, _avatar, saveChildren: false);
        saved.IsError.Should().BeFalse(saved.Message);
        var loaded = await holons.LoadHolonAsync<T>(holon.Id, loadChildren: false);
        loaded.IsError.Should().BeFalse(loaded.Message);
        same(holon, loaded.Result);

        var firstVersion = loaded.Result.Version;
        change(loaded.Result);
        var again = await holons.SaveHolonAsync<T>(loaded.Result, _avatar, saveChildren: false);
        again.IsError.Should().BeFalse(again.Message);
        var reloaded = await holons.LoadHolonAsync<T>(holon.Id, loadChildren: false);
        reloaded.IsError.Should().BeFalse(reloaded.Message);
        same(loaded.Result, reloaded.Result);

        // The version before the change loads too, with the lists it had then.
        reloaded.Result.Version.Should().BeGreaterThan(firstVersion);
        var older = await holons.LoadHolonAsync<T>(holon.Id, loadChildren: false, version: firstVersion);
        older.IsError.Should().BeFalse(older.Message);
        same(holon, older.Result);
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public Task NftCollectionLists(bool mongo, bool hyperDriveV2) => SaveLoadChangeSave(mongo, hyperDriveV2,
        new Web4NFTCollection
        {
            Web4NFTIds = { Guid.NewGuid().ToString() }, Tags = new List<string> { "a" },
            MetaData = new Dictionary<string, string> { ["edition"] = "first" },
            ParentWeb5NFTCollectionIds = new List<Guid> { Guid.NewGuid() }
        },
        x => x.Web4NFTIds.Add(Guid.NewGuid().ToString()),
        (expected, actual) =>
        {
            actual.Web4NFTIds.Should().Equal(expected.Web4NFTIds);
            actual.Tags.Should().Equal(expected.Tags);
            actual.MetaData.Should().Equal(expected.MetaData);
            actual.ParentWeb5NFTCollectionIds.Should().Equal(expected.ParentWeb5NFTCollectionIds);
        });

    [Theory]
    [MemberData(nameof(Stores))]
    public Task GeoNftCollectionLists(bool mongo, bool hyperDriveV2) => SaveLoadChangeSave(mongo, hyperDriveV2,
        new Web4GeoNFTCollection
        {
            Web4GeoNFTIds = { Guid.NewGuid().ToString() }, ParentWeb5GeoNFTCollectionIds = new List<Guid> { Guid.NewGuid() }
        },
        x => x.Web4GeoNFTIds.Add(Guid.NewGuid().ToString()),
        (expected, actual) =>
        {
            actual.Web4GeoNFTIds.Should().Equal(expected.Web4GeoNFTIds);
            actual.ParentWeb5GeoNFTCollectionIds.Should().Equal(expected.ParentWeb5GeoNFTCollectionIds);
        });

    [Theory]
    [MemberData(nameof(Stores))]
    public Task GamePlatforms(bool mongo, bool hyperDriveV2) => SaveLoadChangeSave(mongo, hyperDriveV2,
        new Game { SupportedPlatforms = { "PC" }, Version = "2.1.0" },
        x => x.SupportedPlatforms.Add("Phone"),
        (expected, actual) =>
        {
            actual.SupportedPlatforms.Should().Equal(expected.SupportedPlatforms);
            actual.Version.Should().Be(expected.Version);
        });

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task ACollectionStoredByAnEarlierVersionKeepsItsValuesWhenEdited(bool mongo, bool hyperDriveV2)
    {
        var holons = await HolonsAsync(mongo, hyperDriveV2);
        var first = Guid.NewGuid().ToString();
        var record = new Holon { Id = Guid.NewGuid(), Name = "collection", CreatedByAvatarId = _avatar };
        record.MetaData["Web4NFTIds"] = new List<string> { first };
        record.MetaData["Tags"] = new List<string> { "a" };
        record.MetaData["ImageUrl"] = "picture";
        record.MetaData["Image"] = new byte[] { 1, 2, 3 };
        (await holons.SaveHolonAsync(record, _avatar)).IsError.Should().BeFalse();

        var loaded = await holons.LoadHolonAsync<Web4NFTCollection>(record.Id, loadChildren: false);
        loaded.IsError.Should().BeFalse(loaded.Message);
        var second = Guid.NewGuid().ToString();
        loaded.Result.Web4NFTIds.Add(second);
        (await holons.SaveHolonAsync<Web4NFTCollection>(loaded.Result, _avatar, saveChildren: false)).IsError.Should().BeFalse();

        var again = await holons.LoadHolonAsync<Web4NFTCollection>(record.Id, loadChildren: false);
        again.IsError.Should().BeFalse(again.Message);
        again.Result.Web4NFTIds.Should().Equal(first, second);
        again.Result.Tags.Should().Equal("a");
        again.Result.ImageUrl.Should().Be("picture");
        again.Result.Image.Should().Equal(1, 2, 3);
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task AStoredListThatCannotBeReadIsNotSavedOver(bool mongo, bool hyperDriveV2)
    {
        var holons = await HolonsAsync(mongo, hyperDriveV2);
        var record = new Holon { Id = Guid.NewGuid(), Name = "collection", CreatedByAvatarId = _avatar };
        record.MetaData["Web4NFTIds"] = "not a list";
        (await holons.SaveHolonAsync(record, _avatar)).IsError.Should().BeFalse();

        var loaded = await holons.LoadHolonAsync<Web4NFTCollection>(record.Id, loadChildren: false);
        if (!loaded.IsError)
        {
            loaded.Result.Web4NFTIds.Add(Guid.NewGuid().ToString());
            var saved = await holons.SaveHolonAsync<Web4NFTCollection>(loaded.Result, _avatar, saveChildren: false);
            saved.IsError.Should().BeTrue();
            saved.Message.Should().Contain("Web4NFTIds");
        }

        var raw = await holons.LoadHolonAsync(record.Id, loadChildren: false);
        raw.IsError.Should().BeFalse(raw.Message);
        raw.Result.MetaData["Web4NFTIds"].ToString().Should().Be("not a list");
    }

    public void Dispose()
    {
        OASISRequestContext.CurrentAvatarId = null;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
        (_provider as IDisposable)?.Dispose();
        _directory.Delete(recursive: true);
    }
}
