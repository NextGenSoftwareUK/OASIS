using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.DuckDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.ProviderCoverage;

// The WebAPI namespace has its own Avatar entity, which would win over the using above.
using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>The shipping DuckDB provider against a real embedded database file. Signed: Tess (Claude).</summary>
public sealed class DuckDbProviderRoundTripTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("oasis-duckdb-").FullName;
    private readonly DuckDBOASIS _provider;

    public DuckDbProviderRoundTripTests()
    {
        _provider = new DuckDBOASIS($"Data Source={Path.Combine(_directory, "store.duckdb")}");
        var activated = _provider.ActivateProvider();
        activated.IsError.Should().BeFalse(activated.Message);
    }

    public void Dispose()
    {
        _provider.DeActivateProvider();
        try { Directory.Delete(_directory, true); }
        catch (IOException) { /* the engine may still hold the file; it is in the temp folder */ }
    }

    [Fact]
    public async Task Avatars_and_details_are_saved_found_and_deleted()
    {
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "duck-user", Email = "duck@example.invalid", FirstName = "Duck" };
        (await _provider.SaveAvatarAsync(avatar)).IsSaved.Should().BeTrue();
        var detail = new AvatarDetail { Id = avatar.Id, Username = "duck-user", Email = "duck@example.invalid" };
        (await _provider.SaveAvatarDetailAsync(detail)).IsSaved.Should().BeTrue();

        _provider.LoadAvatar(avatar.Id).Result.Username.Should().Be("duck-user");
        _provider.LoadAvatarByUsername("duck-user").Result.Id.Should().Be(avatar.Id);
        _provider.LoadAvatarByEmail("duck@example.invalid").Result.Id.Should().Be(avatar.Id);
        _provider.LoadAvatarByProviderKey(avatar.Id.ToString()).Result.Id.Should().Be(avatar.Id);
        _provider.LoadAvatarByProviderKey("no-such-key").IsError.Should().BeTrue();
        _provider.LoadAllAvatars().Result.Should().ContainSingle();
        _provider.LoadAvatarDetail(avatar.Id).Result.Username.Should().Be("duck-user");
        _provider.LoadAvatarDetailByUsername("duck-user").Result.Id.Should().Be(avatar.Id);
        _provider.LoadAvatarDetailByEmail("duck@example.invalid").Result.Id.Should().Be(avatar.Id);
        _provider.LoadAllAvatarDetails().Result.Should().ContainSingle();

        _provider.DeleteAvatarByUsername("duck-user").IsDeleted.Should().BeTrue();
        _provider.LoadAvatar(avatar.Id).IsError.Should().BeTrue();
        _provider.DeleteAvatarByEmail("duck@example.invalid", false).IsDeleted.Should().BeTrue();
        _provider.LoadAvatarDetail(avatar.Id).IsError.Should().BeTrue();
        _provider.DeleteAvatar(avatar.Id, false).IsError.Should().BeTrue();
        _provider.DeleteAvatarByUsername("duck-user").IsError.Should().BeTrue();
        _provider.DeleteAvatarByEmail("duck@example.invalid").IsError.Should().BeTrue();
        _provider.LoadAvatarByUsername("duck-user").IsError.Should().BeTrue();
        _provider.LoadAvatarByEmail("duck@example.invalid").IsError.Should().BeTrue();
    }

    [Fact]
    public async Task Holon_graphs_are_saved_queried_exported_and_deleted()
    {
        var owner = Guid.NewGuid();
        var child = new Holon { Id = Guid.NewGuid(), Name = "duck-child", CreatedByAvatarId = owner };
        var parent = new Holon
        {
            Id = Guid.NewGuid(), Name = "duck-parent", Description = "a pond", CreatedByAvatarId = owner,
            MetaData = new Dictionary<string, object> { ["colour"] = "green", ["size"] = "large" },
            Children = new List<IHolon> { child }
        };

        var saved = await _provider.SaveHolonAsync(parent);
        saved.IsError.Should().BeFalse(saved.Message);
        saved.SavedCount.Should().Be(2);

        _provider.LoadHolon(parent.Id).Result.Name.Should().Be("duck-parent");
        _provider.LoadHolon(parent.Id.ToString()).Result.Id.Should().Be(parent.Id);
        _provider.LoadHolon("no-such-key").IsError.Should().BeTrue();
        _provider.LoadHolonsForParent(parent.Id).Result.Should().ContainSingle(h => h.Id == child.Id);
        _provider.LoadHolonsForParent(parent.Id.ToString()).Result.Should().ContainSingle();
        _provider.LoadHolonsForParent("no-such-key").IsError.Should().BeTrue();
        _provider.LoadAllHolons().Result.Should().HaveCount(2);
        _provider.LoadHolonsByMetaData("colour", "green").Result.Should().ContainSingle(h => h.Id == parent.Id);
        var both = new Dictionary<string, string> { ["colour"] = "green", ["size"] = "small" };
        _provider.LoadHolonsByMetaData(both, MetaKeyValuePairMatchMode.All).Result.Should().BeEmpty();
        _provider.LoadHolonsByMetaData(both, MetaKeyValuePairMatchMode.Any).Result.Should().ContainSingle();

        _provider.ExportAll().Result.Should().HaveCount(2);
        _provider.ExportAllDataForAvatarById(owner).Result.Should().HaveCount(2);
        _provider.ExportAllDataForAvatarByUsername("nobody").IsError.Should().BeTrue();
        _provider.ExportAllDataForAvatarByEmail("nobody@example.invalid").IsError.Should().BeTrue();

        var search = await _provider.SearchAsync(new SearchParams
        {
            SearchOnlyForCurrentAvatar = false,
            SearchGroups = new List<ISearchGroupBase>
            {
                new SearchTextGroup { SearchQuery = "pond", SearchHolons = true, HolonType = HolonType.All }
            }
        });
        search.IsError.Should().BeFalse(search.Message);
        search.Result.SearchResultHolons.Should().ContainSingle(h => h.Id == parent.Id);

        _provider.DeleteHolon(parent.Id).IsDeleted.Should().BeTrue();
        _provider.LoadHolon(parent.Id).Result.IsDeleted.Should().BeTrue();
        _provider.LoadAllHolons().Result.Should().ContainSingle();
        _provider.DeleteHolon(child.Id.ToString()).IsDeleted.Should().BeTrue();
        _provider.DeleteHolonSoft(child.Id, false).Result.Should().BeTrue();
        _provider.DeleteHolon(Guid.NewGuid()).IsError.Should().BeTrue();
        _provider.DeleteHolonSoft(Guid.NewGuid()).IsError.Should().BeTrue();

        _provider.Import(new IHolon[] { new Holon { Name = "imported" } }).Result.Should().BeTrue();
    }
}
