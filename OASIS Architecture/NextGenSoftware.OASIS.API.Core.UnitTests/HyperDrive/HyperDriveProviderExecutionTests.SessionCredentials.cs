using System.Text.Json;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search.Avatrar;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>
/// Session credentials and avatar responses: refresh tokens are stored only as a hash, an avatar written as JSON never
/// carries credentials or wallet key material (the tokens only on the response that issued them), and the public avatar
/// search needs a caller.
/// </summary>
public sealed partial class HyperDriveProviderExecutionTests
{
    private const string PresentedRefresh = "presented-refresh-token-0123456789";

    [Fact]
    public void RefreshTokensAreStoredOnlyAsTheirHashAndTheStoredFormCannotBeUsed()
    {
        var (manager, provider, stored) = CreateRefreshSession();

        var refreshed = manager.RefreshToken(PresentedRefresh, "127.0.0.1");

        Assert.False(refreshed.IsError, refreshed.Message);
        var issued = refreshed.Result.RefreshToken;
        Assert.False(string.IsNullOrEmpty(issued));
        Assert.False(string.IsNullOrEmpty(refreshed.Result.JwtToken));
        Assert.True(AvatarJsonContracts.IsSessionResponse(refreshed.Result));
        // The avatar keeps the hashes: the old token revoked and replaced, the new one active. Neither raw token is stored.
        Assert.All(stored.RefreshTokens, token => Assert.StartsWith(RefreshCredentialStorage.StoredPrefix, token.Token));
        Assert.DoesNotContain(stored.RefreshTokens, token => token.Token == issued || token.Token == PresentedRefresh);
        var old = Assert.Single(stored.RefreshTokens, token => token.Token == RefreshCredentialStorage.StoredForm(PresentedRefresh));
        Assert.NotNull(old.Revoked);
        Assert.Equal(RefreshCredentialStorage.StoredForm(issued), old.ReplacedByToken);
        Assert.Single(stored.RefreshTokens, token => token.IsActive && token.Token == RefreshCredentialStorage.StoredForm(issued));
        Assert.Equal(RefreshCredentialStorage.StoredForm(issued), stored.RefreshToken);
        Assert.True(stored.OwnsToken(issued));
        Assert.False(stored.OwnsToken(RefreshCredentialStorage.StoredForm(issued)));

        // Someone holding a copy of the stored record cannot refresh with the stored value.
        var withStoredValue = manager.RefreshToken(RefreshCredentialStorage.StoredForm(issued), "127.0.0.1");
        Assert.True(withStoredValue.IsError);
        Assert.Null(withStoredValue.Result);
        provider.Verify(value => value.LoadAvatarByRefreshToken(RefreshCredentialStorage.StoredForm(issued), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void AvatarJsonNeverCarriesCredentialsOrKeyMaterialAndTokensOnlyOnTheIssuingResponse()
    {
        var (manager, _, stored) = CreateRefreshSession();
        stored.Password = "$2a$10$stored-password-hash-for-the-json-check";
        stored.ResetToken = "stored-reset";
        stored.VerificationToken = "stored-verification";
        stored.JwtToken = "stored-jwt";
        stored.ProviderWallets = new()
        {
            [ProviderType.TRONOASIS] = new() { new ProviderWallet { Id = Guid.NewGuid(), PublicKey = "public-key", WalletAddress = "wallet-address",
                PrivateKey = "private-key-ciphertext", SecretRecoveryPhrase = "phrase-ciphertext" } }
        };
        var options = AvatarJsonContracts.CreateOptions();

        // A read (self or Wizard): nothing secret.
        var read = JsonSerializer.Serialize<IAvatar>(stored, options);
        foreach (var secret in new[] { "stored-password-hash", "stored-reset", "stored-verification", "stored-jwt",
                     RefreshCredentialStorage.StoredPrefix, "private-key-ciphertext", "phrase-ciphertext" })
            Assert.DoesNotContain(secret, read);
        Assert.Contains("public-key", read);
        Assert.Contains("wallet-address", read);
        using (var document = JsonDocument.Parse(read))
        {
            foreach (var name in new[] { "Password", "ResetToken", "VerificationToken", "RefreshTokens", "JwtToken", "RefreshToken" })
                Assert.False(document.RootElement.TryGetProperty(name, out _), name);
        }
        // The stored avatar itself is unchanged.
        Assert.Equal("private-key-ciphertext", stored.ProviderWallets[ProviderType.TRONOASIS][0].PrivateKey);
        Assert.Equal("stored-jwt", stored.JwtToken);

        // The response that issued the tokens carries them, and nothing else secret.
        var refreshed = manager.RefreshToken(PresentedRefresh, "127.0.0.1");
        Assert.False(refreshed.IsError, refreshed.Message);
        var session = JsonSerializer.Serialize<IAvatar>(refreshed.Result, options);
        using (var document = JsonDocument.Parse(session))
        {
            Assert.Equal(refreshed.Result.JwtToken, document.RootElement.GetProperty("JwtToken").GetString());
            Assert.Equal(refreshed.Result.RefreshToken, document.RootElement.GetProperty("RefreshToken").GetString());
            Assert.False(document.RootElement.TryGetProperty("RefreshTokens", out _));
            Assert.False(document.RootElement.TryGetProperty("Password", out _));
        }
        Assert.DoesNotContain("private-key-ciphertext", session);
    }

    [Fact]
    public async Task PublicAvatarSearchNeedsACallerAndReturnsOtherAvatarsAsDirectoryEntries()
    {
        var provider = CreateActiveProvider();
        var dna = CreateDna();
        dna.OASIS.StorageProviders.ProviderMethodCallTimeOutSeconds = 30;
        var providers = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var caller = Guid.NewGuid();
        var other = new Avatar { Id = Guid.NewGuid(), Username = "other", FirstName = "Ada", LastName = "Lovelace", Email = "other@example.test",
            Password = "$2a$10$other-hash", JwtToken = "other-jwt", IsActive = true };
        var deleted = new Avatar { Id = Guid.NewGuid(), Username = "gone", IsActive = true, DeletedDate = DateTime.UtcNow };
        provider.Setup(value => value.SearchAsync(It.IsAny<ISearchParams>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(() => new OASISResult<ISearchResults>(new SearchResults
                { SearchResultAvatars = new List<IAvatar> { other, deleted }, SearchResultHolons = new List<IHolon>() }));
        var manager = new AvatarManager(provider.Object, dna, providers);

        var anonymous = await manager.SearchAvatarsAsync(Guid.Empty, "o");
        Assert.True(anonymous.IsError);
        Assert.Null(anonymous.Result);

        var found = await manager.SearchAvatarsAsync(caller, "o");
        Assert.False(found.IsError, found.Message);
        var entry = Assert.Single(found.Result);
        Assert.Equal(other.Id, entry.Id);
        Assert.Equal("other", entry.Username);
        Assert.Equal("Ada", entry.FirstName);
        Assert.Null(entry.Email);
        Assert.Null(entry.Password);
        Assert.Null(entry.JwtToken);
    }

    private (AvatarManager manager, Mock<IOASISStorageProvider> provider, Avatar stored) CreateRefreshSession()
    {
        var provider = CreateActiveProvider();
        var dna = CreateDna();
        dna.OASIS.Security = new SecuritySettings { SecretKey = "unit-test-signing-key-0123456789abcdef0123456789", RefreshTokenExpirationDays = 7 };
        dna.OASIS.StorageProviders.ProviderMethodCallTimeOutSeconds = 30;
        var providers = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var stored = new Avatar
        {
            Id = Guid.NewGuid(), Username = "session-owner", IsActive = true,
            Password = "$2a$10$N9qo8uLOickgx2ZMRZoMyeIjZAgcfl7p92ldGxad68LJZdL17lhWy",
            AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            RefreshTokens = new()
            {
                new RefreshToken { Token = RefreshCredentialStorage.StoredForm(PresentedRefresh),
                    Created = DateTime.UtcNow.AddMinutes(-5), Expires = DateTime.UtcNow.AddDays(1) }
            }
        };
        provider.Setup(value => value.LoadAvatarByRefreshToken(It.IsAny<string>(), It.IsAny<int>()))
            .Returns((string token, int _) => stored.RefreshTokens.Any(credential => credential.Token == token)
                ? new OASISResult<IAvatar>(stored) : new OASISResult<IAvatar>());
        provider.Setup(value => value.LoadAvatar(stored.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(stored));
        provider.Setup(value => value.SaveAvatar(It.IsAny<IAvatar>()))
            .Returns((IAvatar value) => new OASISResult<IAvatar>(value) { IsSaved = true });
        // A save of an avatar with a pending password reset first reads the stored copy.
        provider.Setup(value => value.LoadAvatar(stored.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(stored));
        return (new AvatarManager(provider.Object, dna, providers), provider, stored);
    }
}
