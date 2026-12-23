using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search.Avatrar;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Search shows a caller their own records, public records and the public directory, whatever they ask for.</summary>
public class SearchForCallerTests
{
    private static readonly Guid Caller = Guid.NewGuid(), Other = Guid.NewGuid();

    [Fact]
    public async Task OtherAvatarsAreReturnedWithDirectoryFieldsOnly()
    {
        var parameters = Text();
        parameters.AvatarId = Other;
        var result = await Create(out _).SearchForCallerAsync(Caller, parameters);
        Assert.False(result.IsError, result.Message);
        Assert.Equal(Caller, parameters.AvatarId);
        var other = Assert.Single(result.Result.SearchResultAvatars, avatar => avatar.Id == Other);
        Assert.Equal("other", other.Username);
        Assert.Null(other.Email);
        Assert.All(result.Result.SearchResultAvatars, avatar =>
        {
            Assert.True(string.IsNullOrEmpty(avatar.Password));
            Assert.True(string.IsNullOrEmpty(avatar.ResetToken));
            Assert.True(string.IsNullOrEmpty(avatar.VerificationToken));
            Assert.True(avatar.RefreshTokens == null || avatar.RefreshTokens.Count == 0);
            Assert.True(avatar.MetaData == null || !avatar.MetaData.ContainsKey("secret"));
        });
        Assert.Equal("caller@example.org", Assert.Single(result.Result.SearchResultAvatars, avatar => avatar.Id == Caller).Email);
    }

    [Fact]
    public async Task OnlyHolonsTheCallerMayReadAreReturned()
    {
        var result = await Create(out var ids).SearchForCallerAsync(Caller, Text());
        Assert.False(result.IsError, result.Message);
        var found = result.Result.SearchResultHolons.Select(holon => holon.Id).ToList();
        Assert.Contains(ids["own"], found);
        Assert.DoesNotContain(ids["private"], found);
        Assert.DoesNotContain(ids["otherAvatarHolon"], found);
        Assert.Equal(found.Count + result.Result.SearchResultAvatars.Count, result.Result.NumberOfResults);
    }

    public static TheoryData<SearchParams> PrivateMatches => new()
    {
        Text(new SearchAvatarParams { Email = true }),
        Text(new SearchAvatarParams { MetaData = true }),
        Text(new SearchAvatarParams { SearchAvatarWalletParams = new SearchAvatarWalletParams { Balance = true } }),
        new SearchParams { SearchOnlyForCurrentAvatar = false, SearchGroups = new() { new SearchDateGroup { SearchAvatars = true } } },
        new SearchParams { SearchOnlyForCurrentAvatar = false, SearchGroups = Text().SearchGroups, FilterByMetaData = new() { ["secret"] = "x" } }
    };

    [Theory, MemberData(nameof(PrivateMatches))]
    public async Task MatchingOnPrivateFieldsNeverRevealsAnotherAvatar(SearchParams parameters)
    {
        var result = await Create(out _).SearchForCallerAsync(Caller, parameters);
        Assert.False(result.IsError, result.Message);
        Assert.DoesNotContain(result.Result.SearchResultAvatars, avatar => avatar.Id == Other);
    }

    [Fact]
    public async Task BroadAvatarSearchIsLimitedToDirectoryFields()
    {
        var parameters = Text(new SearchAvatarParams { SearchAllFields = true, Email = true, MetaData = true });
        await Create(out _).SearchForCallerAsync(Caller, parameters);
        var used = Assert.Single(parameters.SearchGroups).AvatarSearchParams;
        Assert.True(used.Username && used.FirstName && used.LastName);
        Assert.False(used.SearchAllFields || used.Email || used.MetaData);
    }

    [Fact]
    public async Task SearchNeedsACaller() => Assert.True((await Create(out _).SearchForCallerAsync(Guid.Empty, Text())).IsError);

    private static SearchParams Text(SearchAvatarParams mask = null) => new()
    {
        SearchOnlyForCurrentAvatar = false,
        SearchGroups = new() { new SearchTextGroup { SearchQuery = "e", SearchAvatars = true, SearchHolons = true, AvatarSearchParams = mask } }
    };

    private static Avatar Person(Guid id, string name) => new()
    {
        Id = id, Username = name, Email = name + "@example.org", Password = "hash", ResetToken = "reset", VerificationToken = "verify", IsActive = true,
        RefreshTokens = new() { new NextGenSoftware.OASIS.API.Core.Objects.RefreshToken { Token = "session" } },
        MetaData = new Dictionary<string, object> { ["secret"] = "x" }
    };

    private static SearchManager Create(out Dictionary<string, Guid> ids)
    {
        var rows = new Dictionary<string, Holon>
        {
            ["own"] = new() { Id = Guid.NewGuid(), Name = "own", CreatedByAvatarId = Caller },
            ["private"] = new() { Id = Guid.NewGuid(), Name = "private", CreatedByAvatarId = Other },
            ["otherAvatarHolon"] = new() { Id = Other, Name = "other", HolonType = HolonType.Avatar, CreatedByAvatarId = Caller }
        };
        ids = rows.ToDictionary(row => row.Key, row => row.Value.Id);
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.SearchAsync(It.IsAny<ISearchParams>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<ISearchResults>(new SearchResults
            {
                SearchResultAvatars = new() { Person(Caller, "caller"), Person(Other, "other") },
                SearchResultHolons = rows.Values.Cast<IHolon>().ToList()
            }));
        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        return new SearchManager(provider.Object, dna, routing);
    }
}
