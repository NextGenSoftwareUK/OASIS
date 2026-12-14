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
                    NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.AvatarSecretJsonContracts.Configure(options.JsonSerializerOptions);
                })
                .AddApplicationPart(typeof(WalletController).Assembly)
                .AddControllersAsServices();
            builder.Services.AddTransient<WalletController>(_ => new WalletController(wallets));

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

        public async Task<Guid> SeedWalletAsync(ProviderType chain, string name)
        {
            var wallet = new ProviderWallet
            {
                WalletId = Guid.NewGuid(), ProviderType = chain, Name = name, AvatarId = AvatarId, CreatedByAvatarId = AvatarId,
                WalletAddress = "fixture-address-" + Guid.NewGuid().ToString("N"), IsDefaultWallet = true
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
