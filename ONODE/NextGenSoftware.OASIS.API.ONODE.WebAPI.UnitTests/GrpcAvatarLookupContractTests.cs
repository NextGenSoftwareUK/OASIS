using System.Text.Json;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

// Inside the namespace, so it wins over the WebAPI entity of the same name in the parent namespace.
using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// The gRPC avatar lookups that answer with JSON (by Holochain agent id and by EOSIO account name) write the avatar under
/// the same contract as REST, GraphQL and MCP, for the Wizards who may call them: no password hash, reset or verification
/// token, stored refresh credentials or wallet key material.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class GrpcAvatarLookupContractTests
{
    private const string AgentId = "holochain-agent-public-key";

    private static readonly string[] Secrets =
    {
        "stored-password-hash", "stored-jwt", "stored-refresh", "listed-refresh", "stored-reset", "stored-verification",
        "wallet-private-key-ciphertext", "wallet-phrase-ciphertext"
    };

    private static Avatar AvatarWithSecrets() => new Avatar
    {
        Id = Guid.NewGuid(), Username = "agent-owner", Email = "agent-owner@example.test",
        Password = "stored-password-hash", JwtToken = "stored-jwt", RefreshToken = "stored-refresh",
        ResetToken = "stored-reset", VerificationToken = "stored-verification",
        RefreshTokens = new() { new RefreshToken { Token = "listed-refresh" } },
        ProviderWallets = new()
        {
            [ProviderType.HoloOASIS] = new()
            {
                new ProviderWallet
                {
                    Id = Guid.NewGuid(), ProviderType = ProviderType.HoloOASIS, PublicKey = AgentId, WalletAddress = "agent-address",
                    PrivateKey = "wallet-private-key-ciphertext", SecretRecoveryPhrase = "wallet-phrase-ciphertext"
                }
            }
        }
    };

    private static void AssertPublicAvatarOnly(string json)
    {
        Assert.Contains("agent-owner", json);
        Assert.Contains(AgentId, json);
        foreach (var secret in Secrets)
            Assert.DoesNotContain(secret, json);
    }

    /// <summary>The options both lookups write with; the EOSIO one needs an EOSIO provider, so it is checked here.</summary>
    [Fact]
    public void SharedOptionsWriteAnAvatarWithoutCredentialsOrWalletKeys()
    {
        IAvatar avatar = AvatarWithSecrets();

        AssertPublicAvatarOnly(JsonSerializer.Serialize(avatar, AvatarSecretJsonContracts.Options));
    }

    [Fact]
    public async Task AvatarForHolochainAgentIdIsWrittenWithoutCredentialsOrWalletKeys()
    {
        var avatar = AvatarWithSecrets();
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.HoloOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        provider.Object.ProviderName = "grpc-avatar-lookup";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        provider.Setup(p => p.LoadAvatarByPublicKey(AgentId, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(avatar));
        provider.Setup(p => p.LoadAvatar(avatar.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(avatar));

        var shared = ProviderManager.Instance;
        var previousDna = Boot.OASISDNA;
        var previousSharedDna = shared.OASISDNA;
        var previousProvider = shared.CurrentStorageProvider;
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.Legacy,
                StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30, LogSwitchingProviders = false }
            }
        };
        // Another test may have left its own SQLite provider in the shared registry; this collection runs alone, so clear the slot.
        NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.UnRegisterProvider(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SQLLiteDBOASIS);
        Assert.True(shared.RegisterProvider(provider.Object));
        try
        {
            Assert.False(shared.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
            Boot.OASISDNA = dna;
            shared.OASISDNA = dna;

            var response = await new HolochainGrpcService().GetAvatarForHolochainAgentId(new HoloByAgentIdRequest { AgentId = AgentId }, null!);

            Assert.False(response.IsError, response.Message);
            AssertPublicAvatarOnly(response.Json);
        }
        finally
        {
            Boot.OASISDNA = previousDna;
            shared.OASISDNA = previousSharedDna;
            // Only while it is still the registered instance: re-activating a provider another test already removed
            // would register it again for every later test.
            if (previousProvider != null && !ReferenceEquals(previousProvider, provider.Object)
                && ReferenceEquals(shared.GetStorageProvider(previousProvider.ProviderType.Value), previousProvider))
                shared.SetAndActivateCurrentStorageProvider(previousProvider);
            shared.UnRegisterProvider(provider.Object);
        }
    }
}
