using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// Search never returns credentials or key material: not the password hash, the JWT, refresh tokens, reset or verification
/// tokens, nor wallet private keys and recovery phrases (encrypted or not), in any HyperDrive mode, sync or async.
/// The stored records the provider returned are left as they were.
/// </summary>
public class SearchCredentialRedactionTests
{
    private static readonly string[] Secrets =
    {
        "stored-password-hash", "stored-jwt", "stored-refresh-token", "listed-refresh-token",
        "stored-reset-token", "stored-verification-token", "wallet-private-key-ciphertext", "wallet-recovery-phrase-ciphertext"
    };

    public static TheoryData<string, bool> Modes => new()
    {
        { HyperDriveModes.Legacy, false }, { HyperDriveModes.Legacy, true },
        { HyperDriveModes.V2, false }, { HyperDriveModes.V2, true }
    };

    [Theory, MemberData(nameof(Modes))]
    public async Task SearchResultsCarryNoCredentialsOrKeyMaterial(string mode, bool asynchronous)
    {
        var stored = new[] { Person(Guid.NewGuid(), "victim"), Person(Guid.NewGuid(), "wizard") };
        var manager = Create(mode, stored, out var provider);
        var parameters = new SearchParams { SearchOnlyForCurrentAvatar = false };

        var result = asynchronous
            ? await manager.SearchAsync(parameters, ProviderType.MongoDBOASIS, loadChildren: false, recursive: false)
            : manager.Search(parameters, ProviderType.MongoDBOASIS, loadChildren: false, recursive: false);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(stored.Select(avatar => avatar.Id), result.Result.SearchResultAvatars.Select(avatar => avatar.Id));
        Assert.All(result.Result.SearchResultAvatars, AssertNoSecrets);
        AssertNoSecretInJson(result);
        Assert.True(asynchronous ? provider.Invocations.Any(call => call.Method.Name == "SearchAsync")
            : provider.Invocations.Any(call => call.Method.Name == "Search"));

        // The provider's records are untouched: redaction works on copies, never on stored or cached objects.
        Assert.All(stored, avatar =>
        {
            Assert.Equal("stored-password-hash", avatar.Password);
            Assert.Equal("stored-refresh-token", avatar.RefreshToken);
            Assert.Equal("listed-refresh-token", Assert.Single(avatar.RefreshTokens).Token);
            Assert.Equal("wallet-private-key-ciphertext", Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]).PrivateKey);
        });
    }

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public async Task CallerSearchCarriesNoCredentialsOrKeyMaterialForAnyAvatarIncludingTheCaller(string mode)
    {
        var caller = Person(Guid.NewGuid(), "caller");
        var manager = Create(mode, new[] { caller, Person(Guid.NewGuid(), "other") }, out _);
        var parameters = new SearchParams
        {
            SearchOnlyForCurrentAvatar = false,
            SearchGroups = new() { new SearchTextGroup { SearchQuery = "e", SearchAvatars = true } }
        };

        var result = await manager.SearchForCallerAsync(caller.Id, parameters, ProviderType.MongoDBOASIS);

        Assert.False(result.IsError, result.Message);
        Assert.Contains(result.Result.SearchResultAvatars, avatar => avatar.Id == caller.Id);
        Assert.All(result.Result.SearchResultAvatars, AssertNoSecrets);
        AssertNoSecretInJson(result);
    }

    private static void AssertNoSecrets(IAvatar avatar)
    {
        Assert.Null(avatar.Password);
        Assert.Null(avatar.JwtToken);
        Assert.Null(avatar.RefreshToken);
        Assert.True(avatar.RefreshTokens == null || avatar.RefreshTokens.Count == 0);
        Assert.Null(avatar.ResetToken);
        Assert.Null(avatar.VerificationToken);
        Assert.All((avatar.ProviderWallets ?? new()).Values.SelectMany(wallets => wallets), wallet =>
        {
            Assert.Null(wallet.PrivateKey);
            Assert.Null(wallet.SecretRecoveryPhrase);
        });
    }

    private static void AssertNoSecretInJson(OASISResult<ISearchResults> result)
    {
        var json = JsonConvert.SerializeObject(result.Result,
            new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore });
        Assert.All(Secrets, secret => Assert.DoesNotContain(secret, json));
        var wire = System.Text.Json.JsonSerializer.Serialize<object>(result.Result.SearchResultAvatars.Cast<object>().ToList(),
            new System.Text.Json.JsonSerializerOptions { ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles });
        Assert.All(Secrets, secret => Assert.DoesNotContain(secret, wire));
    }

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

    private static SearchManager Create(string mode, IReadOnlyList<Avatar> stored, out Mock<IOASISStorageProvider> provider)
    {
        // A storage substitute that returns the stored records as a real provider does; the managers are the shipping ones.
        provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        provider.Object.ProviderName = "search-redaction-fixture";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        provider.Setup(p => p.Search(It.IsAny<ISearchParams>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(() => new OASISResult<ISearchResults>(Found(stored)));
        provider.Setup(p => p.SearchAsync(It.IsAny<ISearchParams>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<ISearchResults>(Found(stored)));
        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = mode;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30, LogSwitchingProviders = false };
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        return new SearchManager(provider.Object, dna, routing);
    }

    private static SearchResults Found(IEnumerable<Avatar> stored) => new()
    {
        SearchResultAvatars = stored.Cast<IAvatar>().ToList(),
        SearchResultHolons = new() { new Holon { Id = Guid.NewGuid(), Name = "a holon", CreatedByAvatarId = Guid.NewGuid() } }
    };
}
