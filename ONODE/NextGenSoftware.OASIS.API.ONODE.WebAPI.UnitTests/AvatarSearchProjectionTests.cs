using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

// Inside the namespace, so it wins over the WebAPI entity of the same name in the parent namespace.
using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// <c>POST api/avatar/search</c> (and its provider route) answers as the signed-in caller: other avatars come back as
/// public directory entries, private holons are left out, and nothing carries tokens, password hashes or key material,
/// whatever the body asks for. The response is checked as the API writes it, with the shipping JSON options.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class AvatarSearchProjectionTests
{
    private static readonly string[] Secrets =
    {
        "stored-password-hash", "stored-jwt", "stored-refresh-token", "listed-refresh-token",
        "stored-reset-token", "stored-verification-token", "wallet-private-key-ciphertext", "wallet-recovery-phrase-ciphertext"
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AvatarSearchReturnsTheCallersProjectionWithoutSecrets(bool providerRoute)
    {
        var caller = Guid.NewGuid();
        var victim = Guid.NewGuid();
        var privateHolon = new Holon { Id = Guid.NewGuid(), Name = "victim private holon", CreatedByAvatarId = victim };
        var ownHolon = new Holon { Id = Guid.NewGuid(), Name = "caller own holon", CreatedByAvatarId = caller };
        var provider = StorageReturning(new SearchResults
        {
            SearchResultAvatars = new List<IAvatar> { Person(caller, "caller"), Person(victim, "victim") },
            SearchResultHolons = new List<IHolon> { privateHolon, ownHolon }
        });

        var shared = ProviderManager.Instance;
        var previousDna = Boot.OASISDNA;
        var previousProvider = shared.CurrentStorageProvider;
        // Another test may have left its own SQLite provider in the shared registry; this collection runs alone, so clear the slot.
        NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.UnRegisterProvider(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SQLLiteDBOASIS);
        Assert.True(shared.RegisterProvider(provider.Object));
        try
        {
            Assert.False(shared.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
            Boot.OASISDNA = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    HyperDriveMode = HyperDriveModes.V2,
                    StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30, LogSwitchingProviders = false }
                }
            };
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = new Avatar { Id = caller, Username = "caller", AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
            var controller = new AvatarProfileController(null!, null!, null!) { ControllerContext = new ControllerContext { HttpContext = context } };
            // The exploit body: everyone's records, and someone else's id as the searcher.
            var body = new SearchParams { AvatarId = victim, SearchOnlyForCurrentAvatar = false };

            var response = providerRoute
                ? await controller.SearchAvatar(body, ProviderType.SQLLiteDBOASIS, false)
                : await controller.SearchAvatar(body);

            var result = response.Result;
            Assert.False(result.IsError, result.Message);
            Assert.Equal(caller, body.AvatarId);
            var victimEntry = Assert.Single(result.Result.SearchResultAvatars, avatar => avatar.Id == victim);
            Assert.Equal("victim", victimEntry.Username);
            Assert.Null(victimEntry.Email);
            Assert.DoesNotContain(result.Result.SearchResultHolons, holon => holon.Id == privateHolon.Id);
            Assert.Contains(result.Result.SearchResultHolons, holon => holon.Id == ownHolon.Id);

            var json = JsonSerializer.Serialize(result, WireOptions());
            Assert.All(Secrets, secret => Assert.DoesNotContain(secret, json));
            Assert.DoesNotContain("victim@example.org", json);
            Assert.DoesNotContain("victim private holon", json);
        }
        finally
        {
            Boot.OASISDNA = previousDna;
            // Only while it is still the registered instance: re-activating a provider another test already removed
            // would register it again for every later test.
            if (previousProvider != null && !ReferenceEquals(previousProvider, provider.Object)
                && ReferenceEquals(shared.GetStorageProvider(previousProvider.ProviderType.Value), previousProvider))
                shared.SetAndActivateCurrentStorageProvider(previousProvider);
            shared.UnRegisterProvider(provider.Object);
        }
    }

    /// <summary>
    /// The storage provider is shared by every request on the node, so the provider routes of <c>api/avatar/search</c> and
    /// <c>api/search</c> refuse a non-Wizard who names another provider or asks to switch it globally, before anything is
    /// switched or searched.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ProviderRoutesRefuseANonWizardWhoWouldSwitchTheNodesProvider(bool searchController, bool setGlobally)
    {
        var current = StorageReturning(new SearchResults(), ProviderType.MongoDBOASIS);
        var other = StorageReturning(new SearchResults(), ProviderType.SQLLiteDBOASIS);
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.Legacy,
                StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30, LogSwitchingProviders = false }
            }
        };
        // A node of its own with two registered providers; the first is the one every request uses.
        var node = new ProviderManager(null, dna);
        Assert.True(node.RegisterProvider(current.Object));
        Assert.True(node.RegisterProvider(other.Object));
        Assert.False(node.SetAndActivateCurrentStorageProvider(current.Object).IsError);
        node.OverrideProviderType = false;

        var instance = typeof(ProviderManager).GetField("_instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var booted = typeof(Boot).GetProperty(nameof(Boot.IsOASISBooted))!;
        var previousManager = instance.GetValue(null);
        var previousBooted = booted.GetValue(null);
        var previousDna = Boot.OASISDNA;
        instance.SetValue(null, node);
        booted.SetValue(null, true);
        Boot.OASISDNA = dna;
        try
        {
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = new Avatar { Id = Guid.NewGuid(), Username = "caller", AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
            var controllerContext = new ControllerContext { HttpContext = context };
            var body = new SearchParams { SearchOnlyForCurrentAvatar = false };

            var result = searchController
                ? await new SearchController { ControllerContext = controllerContext }.Get(body, ProviderType.SQLLiteDBOASIS, setGlobally)
                : (await new AvatarProfileController(null!, null!, null!) { ControllerContext = controllerContext }
                    .SearchAvatar(body, ProviderType.SQLLiteDBOASIS, setGlobally)).Result;

            Assert.True(result.IsError);
            Assert.Equal("NODE_ROUTING_FORBIDDEN", result.ErrorCode);
            Assert.Same(current.Object, node.CurrentStorageProvider);
            Assert.Null(node.DefaultGlobalStorageProvider);
            Assert.False(node.OverrideProviderType);
            Assert.DoesNotContain(current.Invocations.Concat(other.Invocations), call => call.Method.Name is "Search" or "SearchAsync");
        }
        finally
        {
            instance.SetValue(null, previousManager);
            booted.SetValue(null, previousBooted);
            Boot.OASISDNA = previousDna;
        }
    }

    private static JsonSerializerOptions WireOptions()
    {
        // The same options Startup gives MVC, so the assertion is on what clients receive.
        var options = new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
        };
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: true));
        HolonJsonContracts.Configure(options);
        SearchJsonContracts.Configure(options);
        AvatarSecretJsonContracts.Configure(options);
        return options;
    }

    private static Mock<IOASISStorageProvider> StorageReturning(SearchResults stored, ProviderType type = ProviderType.SQLLiteDBOASIS)
    {
        // A storage substitute standing in for the database; the controller, search boundary and managers are the shipping ones.
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(type);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        provider.Object.ProviderName = "avatar-search-fixture-" + type;
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        provider.Setup(p => p.Search(It.IsAny<ISearchParams>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<ISearchResults>(Copy(stored)));
        provider.Setup(p => p.SearchAsync(It.IsAny<ISearchParams>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<ISearchResults>(Copy(stored)));
        return provider;
    }

    private static SearchResults Copy(SearchResults stored) => new()
    {
        SearchResultAvatars = stored.SearchResultAvatars.ToList(),
        SearchResultHolons = stored.SearchResultHolons.ToList()
    };

    private static Avatar Person(Guid id, string name) => new()
    {
        Id = id, Username = name, Email = name + "@example.org", IsActive = true,
        Password = "stored-password-hash", JwtToken = "stored-jwt", RefreshToken = "stored-refresh-token",
        RefreshTokens = new() { new RefreshToken { Token = "listed-refresh-token", CreatedByIp = "203.0.113.7" } },
        ResetToken = "stored-reset-token", VerificationToken = "stored-verification-token",
        ProviderWallets = new()
        {
            [ProviderType.SolanaOASIS] = new()
            {
                new ProviderWallet
                {
                    Id = Guid.NewGuid(), PublicKey = "public-" + name, ProviderType = ProviderType.SolanaOASIS,
                    PrivateKey = "wallet-private-key-ciphertext", SecretRecoveryPhrase = "wallet-recovery-phrase-ciphertext"
                }
            }
        }
    };
}
