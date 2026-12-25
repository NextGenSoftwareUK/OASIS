using System.Text.Json;
using HotChocolate;
using HotChocolate.Execution;
using HotChocolate.Types;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The WEB4 response contract for avatar reads (get-by-id and the other SharedView reads for the avatar themselves or a
/// Wizard, get-all-avatars): no JWT, refresh token or stored refresh credentials, no password hash or reset and
/// verification tokens, and no wallet private keys or recovery phrases, encrypted or not.
/// </summary>
public class AvatarResponseContractTests
{
    [Fact]
    public void SelfAndWizardAvatarReadsCarryNoCredentialsOrWalletKeyMaterial()
    {
        var avatar = StoredAvatar();
        var options = ResponseOptions();

        var single = JsonSerializer.Serialize(new OASISResult<IAvatar>(avatar), options);
        var all = JsonSerializer.Serialize(new OASISResult<IEnumerable<IAvatar>>(new List<IAvatar> { avatar }), options);

        foreach (var json in new[] { single, all })
        {
            foreach (var secret in new[] { "stored-jwt", "stored-refresh", "listed-refresh", "stored-password-hash", "stored-reset",
                         "stored-verification", "wallet-private-key-ciphertext", "wallet-phrase-ciphertext" })
                Assert.DoesNotContain(secret, json);
            Assert.Contains("wallet-public-key", json);
            Assert.Contains("wallet-address", json);
            Assert.Contains("contract-reader", json);
        }
        // Only the response is cut down: the stored avatar keeps its values.
        Assert.Equal("wallet-private-key-ciphertext", avatar.ProviderWallets[ProviderType.TRONOASIS][0].PrivateKey);
        Assert.Equal("stored-jwt", avatar.JwtToken);
    }

    [Fact]
    public async Task GraphQlAvatarTypeFollowsTheSameContract()
    {
        // The registration Startup uses.
        var services = new ServiceCollection();
        services.AddGraphQLServer()
            .DisableIntrospection(false)
            .AddType(new AnyType("JSON"))
            .BindRuntimeType<Dictionary<string, object>>("JSON")
            .AddQueryType<Query>()
            .AddMutationType<Mutation>()
            .AddType<GraphQL.Types.AvatarType>()
            .AddType<GraphQL.Types.HolonType>()
            .AddOasisDataTypes()
            .TryAddTypeInterceptor<OASISMethodFieldTypeInterceptor>();
        await using var provider = services.BuildServiceProvider();
        var executor = await provider.GetRequiredService<IRequestExecutorProvider>().GetExecutorAsync();

        // The Avatar type in the schema SDL.
        var schema = executor.Schema.ToString();
        var start = schema.IndexOf("type Avatar ", StringComparison.Ordinal);
        Assert.True(start >= 0, "The schema has no Avatar type.");
        var avatarType = schema.Substring(start, schema.IndexOf('}', start) - start);
        Assert.Contains("jwtToken", avatarType);
        Assert.Contains("providerWallets", avatarType);
        foreach (var hidden in new[] { "password:", "resetToken:", "refreshTokens:" })
            Assert.DoesNotContain(hidden, avatarType);

        // The resolvers behind jwtToken, refreshToken, verificationToken and providerWallets: tokens only on the issuing
        // response (the verification token only on the register reply that kept it), wallets without keys.
        var avatar = StoredAvatar();
        Assert.Null(AvatarJsonContracts.IssuedJwtToken(avatar));
        Assert.Null(AvatarJsonContracts.IssuedRefreshToken(avatar));
        Assert.Null(AvatarJsonContracts.IssuedVerificationToken(avatar));
        var wallet = Assert.Single(AvatarJsonContracts.WalletsWithoutKeys(avatar)[ProviderType.TRONOASIS]);
        Assert.Equal("wallet-public-key", wallet.PublicKey);
        Assert.Null(wallet.PrivateKey);
        Assert.Null(wallet.SecretRecoveryPhrase);
        Assert.Equal("wallet-private-key-ciphertext", avatar.ProviderWallets[ProviderType.TRONOASIS][0].PrivateKey);
    }

    private static NextGenSoftware.OASIS.API.Core.Holons.Avatar StoredAvatar() => new()
    {
        Id = Guid.NewGuid(), Username = "contract-reader", Email = "contract-reader@example.test",
        Password = "stored-password-hash", JwtToken = "stored-jwt", RefreshToken = "stored-refresh",
        ResetToken = "stored-reset", VerificationToken = "stored-verification",
        RefreshTokens = new() { new RefreshToken { Token = "listed-refresh", CreatedByIp = "203.0.113.7" } },
        ProviderWallets = new()
        {
            [ProviderType.TRONOASIS] = new()
            {
                new ProviderWallet
                {
                    Id = Guid.NewGuid(), PublicKey = "wallet-public-key", WalletAddress = "wallet-address",
                    PrivateKey = "wallet-private-key-ciphertext", SecretRecoveryPhrase = "wallet-phrase-ciphertext"
                }
            }
        }
    };

    // The serializer settings WEB4 registers for MVC responses (Startup.AddJsonOptions).
    private static JsonSerializerOptions ResponseOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
        };
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: true));
        HolonJsonContracts.Configure(options);
        SearchJsonContracts.Configure(options);
        AvatarSecretJsonContracts.Configure(options);
        return options;
    }
}
