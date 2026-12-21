using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>HideAuthDetails hides every credential unless the caller asks for a field explicitly.</summary>
public class AvatarAuthHidingDefaultsTests
{
    private static AvatarManager CreateManager(SecuritySettings? security = null)
    {
        var dna = new OASISDNA();
        dna.OASIS.Security = security ?? new SecuritySettings();
        return new AvatarManager(null, dna, new ProviderManager(null, dna));
    }

    private static Avatar CreateAvatar()
    {
        var wallet = new ProviderWallet { Id = Guid.NewGuid(), WalletAddress = "public-address", PrivateKey = "stored-key",
            SecretRecoveryPhrase = "stored-seed", ProviderType = ProviderType.TRONOASIS };
        return new Avatar { Id = Guid.NewGuid(), Username = "public-user", Password = "stored-password",
            VerificationToken = "stored-verification", RefreshToken = "stored-refresh-string",
            RefreshTokens = new() { new RefreshToken { Token = "stored-refresh" } },
            ProviderWallets = new() { [ProviderType.TRONOASIS] = new() { wallet } } };
    }

    [Fact]
    public void NoArgumentsHidesPasswordKeysVerificationTokenAndRefreshTokens()
    {
        var source = CreateAvatar();
        var response = CreateManager().HideAuthDetails(source);
        Assert.Null(response.Password);
        Assert.Null(response.VerificationToken);
        Assert.Null(response.RefreshTokens);
        Assert.Null(response.RefreshToken);
        var wallet = Assert.Single(response.ProviderWallets[ProviderType.TRONOASIS]);
        Assert.Null(wallet.PrivateKey);
        Assert.Null(wallet.SecretRecoveryPhrase);
        Assert.Equal("public-address", wallet.WalletAddress);
        Assert.Equal("public-user", response.Username);
        Assert.Equal("stored-password", source.Password);
        Assert.Equal("stored-verification", source.VerificationToken);
        Assert.Single(source.RefreshTokens);
    }

    [Fact]
    public void ExplicitFalseShowsTheVerificationTokenEvenWhenTheDnaHidesIt()
    {
        var response = CreateManager(new SecuritySettings { HideVerificationToken = true }).HideAuthDetails(CreateAvatar(), hideVerificationToken: false);
        Assert.Equal("stored-verification", response.VerificationToken);
        Assert.Null(response.Password);
        Assert.Null(response.RefreshTokens);
    }

    [Fact]
    public void ExplicitTrueHidesTheVerificationTokenEvenWhenTheDnaShowsIt()
    {
        var response = CreateManager(new SecuritySettings { HideVerificationToken = false }).HideAuthDetails(CreateAvatar(), hideVerificationToken: true);
        Assert.Null(response.VerificationToken);
    }

    [Fact]
    public void ADnaWithTheKeysMissingHidesTheVerificationTokenAndRefreshTokens()
    {
        var security = JsonConvert.DeserializeObject<SecuritySettings>("{\"SecretKey\":\"x\"}")!;
        Assert.True(security.HideVerificationToken);
        Assert.True(security.HideRefreshTokens);
        var response = CreateManager(security).HideAuthDetails(CreateAvatar());
        Assert.Null(response.VerificationToken);
        Assert.Null(response.RefreshTokens);
    }

    [Fact]
    public void ADnaThatTurnsTheKeysOffShowsThemOnlyWhenTheCallerLeavesThemUnset()
    {
        var manager = CreateManager(new SecuritySettings { HideVerificationToken = false, HideRefreshTokens = false });
        var viaDna = manager.HideAuthDetails(CreateAvatar());
        Assert.Equal("stored-verification", viaDna.VerificationToken);
        Assert.Single(viaDna.RefreshTokens);
        var explicitHide = manager.HideAuthDetails(CreateAvatar(), hideVerificationToken: true, hideRefreshTokens: true);
        Assert.Null(explicitHide.VerificationToken);
        Assert.Null(explicitHide.RefreshTokens);
    }

    [Fact]
    public void OnlyACopyTheCallerKeptTheVerificationTokenOnWritesItToJson()
    {
        var options = NextGenSoftware.OASIS.API.Core.Helpers.AvatarJsonContracts.CreateOptions();
        var source = CreateAvatar();

        // Kept by name (the register route for a permitted caller): the copy writes it.
        var kept = CreateManager(new SecuritySettings { HideVerificationToken = true }).HideAuthDetails(source, hideVerificationToken: false);
        Assert.Contains("stored-verification", System.Text.Json.JsonSerializer.Serialize(kept, options));
        Assert.Equal("stored-verification", NextGenSoftware.OASIS.API.Core.Helpers.AvatarJsonContracts.IssuedVerificationToken(kept));

        // Kept only because the DNA turns hiding off: in-process callers see it, a JSON reply does not.
        var viaDna = CreateManager(new SecuritySettings { HideVerificationToken = false }).HideAuthDetails(source);
        Assert.Equal("stored-verification", viaDna.VerificationToken);
        Assert.DoesNotContain("stored-verification", System.Text.Json.JsonSerializer.Serialize(viaDna, options));
        Assert.Null(NextGenSoftware.OASIS.API.Core.Helpers.AvatarJsonContracts.IssuedVerificationToken(viaDna));

        // The stored avatar never writes it.
        Assert.DoesNotContain("stored-verification", System.Text.Json.JsonSerializer.Serialize<IAvatar>(source, options));
    }

    [Fact]
    public void ExplicitFalseShowsRefreshTokensEvenWhenTheDnaHidesThem()
    {
        var response = CreateManager(new SecuritySettings { HideRefreshTokens = true }).HideAuthDetails(CreateAvatar(), hideRefreshTokens: false);
        Assert.Single(response.RefreshTokens);
        Assert.Equal("stored-refresh-string", response.RefreshToken);
    }

    [Fact]
    public void APendingResetTokenIsNeverInAReplyWhateverTheCallerOrDnaAsks()
    {
        var source = CreateAvatar();
        source.ResetToken = "stored-reset-token";
        source.ResetTokenExpires = DateTime.UtcNow.AddHours(1);
        var manager = CreateManager(new SecuritySettings { HideVerificationToken = false, HideRefreshTokens = false });

        foreach (var response in new[]
        {
            manager.HideAuthDetails(source),
            manager.HideAuthDetails(source, hidePassword: false, hidePrivateKeys: false, hideVerificationToken: false, hideRefreshTokens: false)
        })
        {
            Assert.Null(response.ResetToken);
            Assert.Null(response.ResetTokenExpires);
            Assert.DoesNotContain("stored-reset-token", System.Text.Json.JsonSerializer.Serialize(response));
        }

        // The stored avatar keeps its token, so the emailed link still works.
        Assert.Equal("stored-reset-token", source.ResetToken);
        Assert.NotNull(source.ResetTokenExpires);
    }
}
