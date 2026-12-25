using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using RandomNumberGenerator = System.Security.Cryptography.RandomNumberGenerator;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Private keys travel only in the request body, never in the URL (access and proxy logs keep URLs),
/// and a wallet's chain never changes after it is created. These tests run the shipping WalletController,
/// model binding and WalletManager over a real local SQLite store with a throwaway encryption key and
/// throwaway keys generated here. Nothing contacts a chain, and no key value is printed.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class WalletKeyTransportTests
{
    private const string KeyInUrlCode = "PRIVATE_KEY_IN_URL";
    private const string ChainImmutableCode = "WALLET_CHAIN_IMMUTABLE";
    private const string NotProvenCode = "WALLET_NOT_PROVEN";

    public static TheoryData<string> Selectors => new() { "id", "username", "email" };

    [Theory]
    [MemberData(nameof(Selectors))]
    public Task PrivateKeyInTheQueryStringIsRefusedAndNothingIsStored(string selector) => WithHostAsync(async host =>
    {
        var key = KeyHelper.GenerateKeyValuePairAndWalletAddress().PrivateKey;

        using var response = await host.Client.PostAsync(
            $"{host.Route(selector)}/import/private-key?key={Uri.EscapeDataString(key)}&providerToImportTo=EthereumOASIS",
            JsonContent.Create(new { providerToImportTo = "EthereumOASIS" }));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(KeyInUrlCode, ErrorCode(body));
        Assert.True(IsError(body));
        Assert.False(body.Contains(key, StringComparison.Ordinal), "the refusal must not echo the key");
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
    });

    public static TheoryData<string> KeyQueryNames => new()
    {
        "private_key", "PRIVATE-KEY", "PrivateKey", "wif", "mnemonic", "seed", "seedPhrase", "secretPhrase", "secret_phrase", "recoveryPhrase"
    };

    [Theory]
    [MemberData(nameof(KeyQueryNames))]
    public Task KeyMaterialUnderAnyNameInTheQueryStringIsRefused(string name) => WithHostAsync(async host =>
    {
        // A valid body is sent as well: the import must still be refused, because the URL already carried key material.
        var key = KeyHelper.GenerateKeyValuePairAndWalletAddress().PrivateKey;

        using var response = await host.Client.PostAsJsonAsync(
            $"{host.Route("id")}/import/private-key?{Uri.EscapeDataString(name)}={Uri.EscapeDataString(key)}",
            new { key, providerToImportTo = "EthereumOASIS" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(KeyInUrlCode, ErrorCode(body));
        Assert.False(body.Contains(key, StringComparison.Ordinal), "the refusal must not echo the key");
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
    });

    [Theory]
    [MemberData(nameof(Selectors))]
    public Task RecoveryPhraseInTheQueryStringIsRefused(string selector) => WithHostAsync(async host =>
    {
        var phrase = string.Join(' ', Enumerable.Range(0, 12).Select(_ => Convert.ToHexString(RandomNumberGenerator.GetBytes(3))));

        using var response = await host.Client.PostAsync(
            $"{host.Route(selector)}/import/secret-phrase?secretPhrase={Uri.EscapeDataString(phrase)}&providerType=EthereumOASIS",
            JsonContent.Create(phrase));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(KeyInUrlCode, ErrorCode(body));
        Assert.False(body.Contains(phrase, StringComparison.Ordinal), "the refusal must not echo the phrase");
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
    });

    // Each key-carrying Keys route also refuses its own body field name in the query string.
    public static TheoryData<string, string> KeyRoutesAndTheirKeyFields => new()
    {
        { "/api/keys/link-provider-private-key-to-avatar-by-id", "providerKey" },
        { "/api/keys/link-provider-private-key-to-avatar-by-username", "providerKey" },
        { "/api/keys/get-private-wifi", "source" },
        { "/api/keys/decode-private-wif", "data" },
        { "/api/keys/base58-check-decode", "data" }
    };

    [Theory]
    [MemberData(nameof(KeyRoutesAndTheirKeyFields))]
    public Task AKeyInTheQueryUnderTheRoutesOwnFieldNameIsRefused(string route, string field) => WithHostAsync(async host =>
    {
        var key = KeyHelper.GenerateKeyValuePairAndWalletAddress().PrivateKey;

        using var response = await host.Client.PostAsJsonAsync($"{route}?{field}={Uri.EscapeDataString(key)}", new { });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(KeyInUrlCode, ErrorCode(body));
        Assert.False(body.Contains(key, StringComparison.Ordinal), "the refusal must not echo the key");
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
    });

    [Fact]
    public Task AnOrdinaryKeyQueryParameterIsNotRefused() => WithHostAsync(async host =>
    {
        // Importing by public key takes it as ?key=: a public key is not secret, so that route is not filtered.
        var pair = KeyHelper.GenerateKeyValuePairAndWalletAddress();

        using var response = await host.Client.PostAsync(
            $"{host.Route("id")}/import/public-key?key={Uri.EscapeDataString(pair.PublicKey)}&walletAddress={Uri.EscapeDataString(pair.WalletAddressLegacy)}&providerToImportTo=EthereumOASIS",
            content: null);
        var body = await response.Content.ReadAsStringAsync();

        Assert.NotEqual(KeyInUrlCode, ErrorCode(body));
        Assert.NotEqual(HttpStatusCode.BadRequest, response.StatusCode);
    });

    [Theory]
    [MemberData(nameof(Selectors))]
    public Task PrivateKeyInTheBodyImportsTheWallet(string selector) => WithHostAsync(async host =>
    {
        var pair = KeyHelper.GenerateKeyValuePairAndWalletAddress();

        using var response = await host.Client.PostAsJsonAsync($"{host.Route(selector)}/import/private-key",
            new { key = pair.PrivateKey, providerToImportTo = "EthereumOASIS" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"import returned {(int)response.StatusCode}: {Message(body)}");
        Assert.False(IsError(body), Message(body));
        Assert.False(body.Contains(pair.PrivateKey, StringComparison.Ordinal), "the import response must not echo the key");
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.Equal(ProviderType.EthereumOASIS, stored.ProviderType);
        Assert.False(string.IsNullOrWhiteSpace(stored.PublicKey));
        Assert.False(string.IsNullOrWhiteSpace(stored.PrivateKey), "the imported wallet must hold its (encrypted) private key");
        Assert.False(stored.PrivateKey == pair.PrivateKey, "the stored private key must be encrypted");
    });

    [Theory]
    [MemberData(nameof(Selectors))]
    public Task UpdateWithADifferentChainIsRefusedAndTheWalletIsUnchanged(string selector) => WithHostAsync(async host =>
    {
        var wallet = await host.SeedWalletAsync(ProviderType.EthereumOASIS, "original name");

        using var response = await host.Client.PutAsJsonAsync($"{host.Route(selector)}/wallet/{wallet}",
            new { name = "renamed", description = "changed", walletProviderType = "SolanaOASIS" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ChainImmutableCode, ErrorCode(body));
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.SolanaOASIS));
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.Equal(wallet, stored.WalletId);
        Assert.Equal(ProviderType.EthereumOASIS, stored.ProviderType);
        Assert.Equal("original name", stored.Name);
    });

    [Theory]
    [MemberData(nameof(Selectors))]
    public Task UpdateWithoutAChainKeepsTheChain(string selector) => WithHostAsync(async host =>
    {
        var wallet = await host.SeedWalletAsync(ProviderType.EthereumOASIS, "original name");

        using var response = await host.Client.PutAsJsonAsync($"{host.Route(selector)}/wallet/{wallet}",
            new { name = "renamed", description = "changed" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"update returned {(int)response.StatusCode}: {Message(body)}");
        Assert.False(IsError(body), Message(body));
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.Equal(wallet, stored.WalletId);
        Assert.Equal(ProviderType.EthereumOASIS, stored.ProviderType);
        Assert.Equal("renamed", stored.Name);
        Assert.Equal("changed", stored.Description);
    });

    [Fact]
    public Task UpdateNamingTheSameChainSucceeds() => WithHostAsync(async host =>
    {
        var wallet = await host.SeedWalletAsync(ProviderType.EthereumOASIS, "original name");

        using var response = await host.Client.PutAsJsonAsync($"{host.Route("id")}/wallet/{wallet}",
            new { name = "renamed", walletProviderType = "EthereumOASIS" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"update returned {(int)response.StatusCode}: {Message(body)}");
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.Equal(ProviderType.EthereumOASIS, stored.ProviderType);
        Assert.Equal("renamed", stored.Name);
    });

    [Fact]
    public Task SynchronousManagerUpdatesAlsoRefuseAChainChange() => WithHostAsync(async host =>
    {
        var wallet = await host.SeedWalletAsync(ProviderType.EthereumOASIS, "original name");

        var results = new[]
        {
            host.Wallets.UpdateWalletForAvatarById(host.AvatarId, wallet, "renamed", "changed", ProviderType.SolanaOASIS),
            host.Wallets.UpdateWalletForAvatarByUsername(host.Username, wallet, "renamed", "changed", ProviderType.SolanaOASIS),
            host.Wallets.UpdateWalletForAvatarByEmail(host.Email, wallet, "renamed", "changed", ProviderType.SolanaOASIS)
        };

        Assert.All(results, result =>
        {
            Assert.True(result.IsError);
            Assert.Equal(ChainImmutableCode, result.ErrorCode);
        });
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.Equal(ProviderType.EthereumOASIS, stored.ProviderType);
        Assert.Equal("original name", stored.Name);
    });

    [Fact]
    public Task WifAndBase58KeyOperationsTakeTheKeyFromTheBodyNotTheUrl() => WithHostAsync(async host =>
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        var wif = WifUtility.GetPrivateWif(secret);

        using (var decode = await host.Client.PostAsJsonAsync("/api/keys/decode-private-wif", new { data = wif }))
        {
            var body = await decode.Content.ReadAsStringAsync();
            Assert.True(decode.StatusCode == HttpStatusCode.OK, $"decode-private-wif returned {(int)decode.StatusCode}");
            Assert.False(IsError(body), Message(body));
            Assert.Equal(secret, Field(body, "result")!.Value.GetBytesFromBase64());
        }

        using (var base58 = await host.Client.PostAsJsonAsync("/api/keys/base58-check-decode", new { data = wif }))
        {
            var body = await base58.Content.ReadAsStringAsync();
            Assert.True(base58.StatusCode == HttpStatusCode.OK, $"base58-check-decode returned {(int)base58.StatusCode}");
            Assert.False(IsError(body), Message(body));
            Assert.Equal(secret, Field(body, "result")!.Value.GetBytesFromBase64());
        }

        using (var encode = await host.Client.PostAsJsonAsync("/api/keys/get-private-wifi", new { source = Convert.ToBase64String(secret) }))
        {
            var body = await encode.Content.ReadAsStringAsync();
            Assert.True(encode.StatusCode == HttpStatusCode.OK, $"get-private-wifi returned {(int)encode.StatusCode}");
            Assert.False(IsError(body), Message(body));
            Assert.Equal(wif, Field(body, "result")!.Value.GetString());
        }

        // The old forms carried the key in the URL path. They no longer exist.
        foreach (var url in new[]
                 {
                     $"/api/keys/decode-private-wif/{wif}",
                     $"/api/keys/base58-check-decode/{wif}",
                     $"/api/keys/get-private-wifi/{Uri.EscapeDataString(Convert.ToBase64String(secret))}"
                 })
        {
            using var old = await host.Client.PostAsync(url, content: null);
            Assert.Equal(HttpStatusCode.NotFound, old.StatusCode);
        }

        // A key sent in the query string as well is refused before any key work.
        foreach (var route in new[] { "get-private-wifi", "decode-private-wif", "base58-check-decode" })
        {
            using var inUrl = await host.Client.PostAsJsonAsync($"/api/keys/{route}?wif={Uri.EscapeDataString(wif)}", new { data = wif });
            Assert.Equal(HttpStatusCode.BadRequest, inUrl.StatusCode);
            Assert.Equal(KeyInUrlCode, ErrorCode(await inUrl.Content.ReadAsStringAsync()));
        }
    });

    [Fact]
    public void NoWebApiRouteTakesKeyMaterialAsAPathValue()
    {
        var keyMaterialName = new System.Text.RegularExpressions.Regex(
            @"^(private_?key\w*|wif|seed\w*|mnemonic\w*|secret_?(phrase|recovery)\w*|recovery\w*)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var routeParameter = new System.Text.RegularExpressions.Regex(@"\{([^}:?=*]+)");
        var offending = new List<string>();

        foreach (var controller in typeof(WalletController).Assembly.GetTypes()
                     .Where(type => typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(type) && !type.IsAbstract))
        foreach (var action in controller.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
        foreach (var route in action.GetCustomAttributes(inherit: true).OfType<Microsoft.AspNetCore.Mvc.Routing.IRouteTemplateProvider>())
        {
            var template = route.Template ?? string.Empty;
            var names = routeParameter.Matches(template).Select(match => match.Groups[1].Value).ToList();
            // A key operation's route may carry selectors (who, which wallet, which chain), never anything else.
            var keyOperation = template.Contains("private-wif", StringComparison.OrdinalIgnoreCase)
                               || template.Contains("private-wifi", StringComparison.OrdinalIgnoreCase)
                               || template.Contains("base58-check-decode", StringComparison.OrdinalIgnoreCase)
                               || template.Contains("private-key", StringComparison.OrdinalIgnoreCase)
                               || template.Contains("secret-phrase", StringComparison.OrdinalIgnoreCase);

            if (names.Any(keyMaterialName.IsMatch) || (keyOperation && names.Except(new[] { "id", "avatarId", "username", "email", "walletId", "providerType" }, StringComparer.OrdinalIgnoreCase).Any()))
                offending.Add($"{controller.Name}.{action.Name}: {template}");
        }

        Assert.True(offending.Count == 0, "Routes that carry key material in the URL path: " + string.Join("; ", offending));
    }

    [Theory]
    [MemberData(nameof(Selectors))]
    public Task CreatingAWatchOnlyWalletAsTheDefaultIsRefused(string selector) => WithHostAsync(async host =>
    {
        using var response = await host.Client.PostAsJsonAsync($"{host.Route(selector)}/create-wallet",
            new { name = "watch-only", description = "no key", walletProviderType = "EthereumOASIS", generateKeyPair = false, isDefaultWallet = true });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(IsError(body), "a wallet OASIS holds no key for must not become the default");
        Assert.Equal(NotProvenCode, ErrorCode(body));
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
    });

    [Fact]
    public Task SynchronousManagerCreatesAlsoRefuseAWatchOnlyDefault() => WithHostAsync(async host =>
    {
        var results = new[]
        {
            host.Wallets.CreateWalletForAvatarById(host.AvatarId, "watch-only", "no key", ProviderType.EthereumOASIS, generateKeyPair: false, isDefaultWallet: true),
            host.Wallets.CreateWalletForAvatarByUsername(host.Username, "watch-only", "no key", ProviderType.EthereumOASIS, generateKeyPair: false, isDefaultWallet: true),
            host.Wallets.CreateWalletForAvatarByEmail(host.Email, "watch-only", "no key", ProviderType.EthereumOASIS, generateKeyPair: false, isDefaultWallet: true),
            host.Wallets.CreateWalletWithoutSaving(host.AvatarId, "watch-only", "no key", ProviderType.EthereumOASIS, generateKeyPair: false, isDefaultWallet: true)
        };

        Assert.All(results, result =>
        {
            Assert.True(result.IsError);
            Assert.Equal(NotProvenCode, result.ErrorCode);
        });
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
    });

    [Theory]
    [MemberData(nameof(Selectors))]
    public Task CreatingAWatchOnlyWalletThatIsNotTheDefaultSucceeds(string selector) => WithHostAsync(async host =>
    {
        using var response = await host.Client.PostAsJsonAsync($"{host.Route(selector)}/create-wallet",
            new { name = "watch-only", description = "no key", walletProviderType = "EthereumOASIS", generateKeyPair = false, isDefaultWallet = false });
        var body = await response.Content.ReadAsStringAsync();

        Assert.False(IsError(body), Message(body));
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.False(stored.IsDefaultWallet);
    });

    [Fact]
    public Task SynchronousCreateByEmailFindsTheAvatarByItsEmail() => WithHostAsync(async host =>
    {
        var result = host.Wallets.CreateWalletForAvatarByEmail(host.Email, "by email", "watch-only", ProviderType.EthereumOASIS, generateKeyPair: false);

        Assert.False(result.IsError, result.Message);
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.Equal("by email", stored.Name);
        Assert.Equal(host.AvatarId, stored.AvatarId);
    });

    [Fact]
    public Task SavingANewWatchOnlyWalletAsTheDefaultIsRefused() => WithHostAsync(async host =>
    {
        var newWallet = Guid.NewGuid();
        using var response = await host.Client.PostAsJsonAsync($"{host.Route("id")}/wallets", new Dictionary<string, object[]>
        {
            ["EthereumOASIS"] = new object[]
            {
                new { id = newWallet, walletId = newWallet, providerType = "EthereumOASIS", walletAddress = "fixture-address-" + newWallet.ToString("N"), name = "watch-only", isDefaultWallet = true }
            }
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(IsError(body), $"save returned {(int)response.StatusCode}: {Message(body)}");
        Assert.Equal(NotProvenCode, ErrorCode(body));
        Assert.Empty(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
    });

    [Fact]
    public Task SavingAStoredWatchOnlyWalletAsTheNewDefaultIsRefused() => WithHostAsync(async host =>
    {
        var wallet = await host.SeedWalletAsync(ProviderType.EthereumOASIS, "watch-only", isDefault: false);
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));

        using var response = await host.Client.PostAsJsonAsync($"{host.Route("id")}/wallets", new Dictionary<string, object[]>
        {
            ["EthereumOASIS"] = new object[]
            {
                new { id = wallet, walletId = wallet, providerType = "EthereumOASIS", walletAddress = stored.WalletAddress, name = "watch-only", isDefaultWallet = true }
            }
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(IsError(body), $"save returned {(int)response.StatusCode}: {Message(body)}");
        Assert.Equal(NotProvenCode, ErrorCode(body));
        Assert.False(Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS)).IsDefaultWallet);
    });

    [Fact]
    public Task SavingTheWalletListBackUnchangedKeepsAnExistingWatchOnlyDefault() => WithHostAsync(async host =>
    {
        // The first wallet linked on a chain becomes its default even when it is watch-only (KeyManager.AddLinkedWallet).
        // Saving the list back unchanged must still work.
        var wallet = await host.SeedWalletAsync(ProviderType.EthereumOASIS, "first on chain");
        var stored = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));

        using var response = await host.Client.PostAsJsonAsync($"{host.Route("id")}/wallets", new Dictionary<string, object[]>
        {
            ["EthereumOASIS"] = new object[]
            {
                new { id = wallet, walletId = wallet, providerType = "EthereumOASIS", walletAddress = stored.WalletAddress, name = "renamed", isDefaultWallet = true }
            }
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"save returned {(int)response.StatusCode}: {Message(body)}");
        Assert.False(IsError(body), Message(body));
        var after = Assert.Single(await host.StoredWalletsAsync(ProviderType.EthereumOASIS));
        Assert.True(after.IsDefaultWallet);
        Assert.Equal("renamed", after.Name);
    });

    private static string? ErrorCode(string body) => Field(body, "errorCode")?.GetString();
    private static bool IsError(string body) => Field(body, "isError")?.GetBoolean() ?? false;
    private static string? Message(string body) => Field(body, "message")?.GetString() ?? body;

    private static JsonElement? Field(string body, string name)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            foreach (var property in document.RootElement.EnumerateObject())
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    return property.Value.Clone();
        }
        catch (JsonException)
        {
        }
        return null;
    }

    private static async Task WithHostAsync(Func<Host, Task> test)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-wallet-transport-");
        try
        {
            // Another test may have left its own SQLite provider in the shared registry; this collection runs alone, so clear the slot.
            NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.UnRegisterProvider(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SQLLiteDBOASIS);
            using var provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "wallets.db")};Pooling=False");
            var activated = await provider.ActivateProviderAsync();
            Assert.False(activated.IsError, activated.Message);
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    HyperDriveMode = HyperDriveModes.V2,
                    StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                    Security = new SecuritySettings
                    {
                        OASISProviderPrivateKeys = new EncryptionSettings
                        {
                            Rijndael256EncryptionEnabled = true,
                            Rijndael256Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16))
                        }
                    }
                }
            };
            var runtime = new ProviderManager(null, dna)
                { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            Assert.False(runtime.SetAndActivateCurrentStorageProvider(provider).IsError);
            var avatars = new AvatarManager(provider, dna, runtime);
            var wallets = new WalletManager(provider, dna, runtime, avatars);

            var avatarId = Guid.NewGuid();
            var username = "wallet-transport-" + avatarId.ToString("N");
            var avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
            {
                Id = avatarId, Username = username, Email = username + "@example.test", IsActive = true,
                CreatedDate = DateTime.UtcNow, Version = 1, VersionId = Guid.NewGuid(),
                AvatarType = new EnumValue<AvatarType>(AvatarType.User),
                ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>()
            };
            var saved = await provider.SaveAvatarAsync(avatar);
            Assert.False(saved.IsError, saved.Message);

            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddControllers()
                .AddJsonOptions(options =>
                {
                    // Same wire options as Startup, so the tests post what real clients post.
                    options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
                    options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: true));
                    NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.HolonJsonContracts.Configure(options.JsonSerializerOptions);
                    NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.WalletJsonContracts.Configure(options.JsonSerializerOptions);
                    NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.AvatarSecretJsonContracts.Configure(options.JsonSerializerOptions);
                })
                .AddApplicationPart(typeof(WalletController).Assembly)
                .AddControllersAsServices();
            builder.Services.AddTransient<WalletController>(_ => new WalletController(wallets));
            builder.Services.AddTransient<WalletTokenController>(_ => new WalletTokenController(wallets));
            builder.Services.AddTransient<KeysController>(_ => new KeysController(new KeyManager(provider, dna, runtime, avatars, wallets)));

            await using var app = builder.Build();
            app.Use(async (context, next) =>
            {
                // Authentication is controlled at the host boundary; the shipping AuthorizeAttribute,
                // model binding and WalletController still run.
                context.Items["Avatar"] = avatar;
                await next(context);
            });
            app.MapControllers();
            await app.StartAsync();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30) };
                await test(new Host(client, provider, wallets, avatarId, username, avatar.Email));
            }
            finally
            {
                await app.StopAsync();
                await provider.DeActivateProviderAsync();
                // Managers built without a provider manager register this instance in the shared one; leaving it there
                // makes every later test that brings its own SQLite provider fail.
                var shared = ProviderManager.Instance;
                if (ReferenceEquals(shared.GetStorageProvider(ProviderType.SQLLiteDBOASIS), provider))
                    shared.UnRegisterProvider(provider);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private sealed record Host(HttpClient Client, SQLLiteDBOASIS Provider, WalletManager Wallets, Guid AvatarId, string Username, string Email)
    {
        public string Route(string selector) => selector switch
        {
            "id" => $"/api/wallet/avatar/{AvatarId}",
            "username" => $"/api/wallet/avatar/username/{Uri.EscapeDataString(Username)}",
            "email" => $"/api/wallet/avatar/email/{Uri.EscapeDataString(Email)}",
            _ => throw new ArgumentOutOfRangeException(nameof(selector))
        };

        public async Task<Guid> SeedWalletAsync(ProviderType chain, string name, bool isDefault = true)
        {
            var wallet = new ProviderWallet
            {
                WalletId = Guid.NewGuid(), ProviderType = chain, Name = name, AvatarId = AvatarId, CreatedByAvatarId = AvatarId,
                WalletAddress = "fixture-address-" + Guid.NewGuid().ToString("N"), IsDefaultWallet = isDefault
            };
            wallet.Id = wallet.WalletId;
            var stored = await Provider.SaveProviderWalletsForAvatarByIdAsync(AvatarId,
                new Dictionary<ProviderType, List<IProviderWallet>> { [chain] = new() { wallet } });
            Assert.False(stored.IsError, stored.Message);
            return wallet.WalletId;
        }

        public async Task<List<IProviderWallet>> StoredWalletsAsync(ProviderType chain)
        {
            var stored = await Provider.LoadProviderWalletsForAvatarByIdAsync(AvatarId);
            Assert.False(stored.IsError, stored.Message);
            return stored.Result != null && stored.Result.TryGetValue(chain, out var list) && list != null
                ? list.Where(wallet => wallet != null).ToList()
                : new List<IProviderWallet>();
        }
    }
}
