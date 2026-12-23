using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    private static (AvatarManager Manager, Avatar Pending, Func<IAvatar> Committed) CreateSaveFixture(string mode)
    {
        var id = Guid.NewGuid();
        var pending = new Avatar {
            Id = id, Username = "save-reply-fixture", IsActive = true, Version = 1, VersionId = Guid.NewGuid(),
            Password = BCrypt.Net.BCrypt.HashPassword("fixture-password", workFactor: 4),
            VerificationToken = "stored-verification",
            RefreshTokens = new() { new RefreshToken { Token = "stored-refresh", Created = DateTime.Today } }
        };
        var dna = CreateDna(mode);
        dna.OASIS.Security = new SecuritySettings();
        var routing = new ProviderManager(null, dna) {
            IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        var provider = CreateActiveProvider();
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        IAvatar? committed = null;
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar value) => {
            committed = value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar value) => {
            committed = value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        routing.RegisterProvider(provider.Object).Should().BeTrue();
        routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        return (new AvatarManager(provider.Object, dna, routing), pending, () => committed!);
    }

    [Theory]
    [InlineData(HyperDriveModes.V2, false)]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    [InlineData(HyperDriveModes.Legacy, true)]
    public async Task PublicSaveReplyCarriesNoCredentialsWhileTheStoredAvatarKeepsThem(string mode, bool synchronous)
    {
        var (manager, pending, committed) = CreateSaveFixture(mode);
        var passwordHash = pending.Password;
        var saved = synchronous ? manager.SaveAvatar(pending) : await manager.SaveAvatarAsync(pending);
        saved.IsError.Should().BeFalse(saved.Message);
        saved.IsSaved.Should().BeTrue();
        saved.Result.Password.Should().BeNull();
        saved.Result.VerificationToken.Should().BeNull();
        saved.Result.RefreshTokens.Should().BeNull();
        saved.Result.RefreshToken.Should().BeNull();
        saved.Result.Username.Should().Be("save-reply-fixture");
        committed().Password.Should().Be(passwordHash);
        committed().VerificationToken.Should().Be("stored-verification");
        committed().RefreshTokens.Should().ContainSingle(token => token.Token == "stored-refresh");
    }
}

public sealed partial class HyperDriveProviderExecutionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveWithHideAuthDetailsFalseReturnsTheStoredCredentials(bool synchronous)
    {
        var (manager, pending, committed) = CreateSaveFixture(HyperDriveModes.Legacy);
        var passwordHash = pending.Password;
        var saved = synchronous ? manager.SaveAvatar(pending, hideAuthDetails: false) : await manager.SaveAvatarAsync(pending, hideAuthDetails: false);
        saved.IsError.Should().BeFalse(saved.Message);
        saved.Result.Password.Should().Be(passwordHash);
        saved.Result.VerificationToken.Should().Be("stored-verification");
        saved.Result.RefreshTokens.Should().ContainSingle(token => token.Token == "stored-refresh");
        committed().Password.Should().Be(passwordHash);
    }

    /// <summary>
    /// Sign-in saves the session and reads the persisted credential back from that save, and refresh does the same, so
    /// hiding the public save reply must leave both working: the reply carries the jwt and the refresh token, and nothing else.
    /// </summary>
    [Fact]
    public async Task SignInAndRefreshStillSucceedWhileTheirRepliesStayHidden()
    {
        const string password = "fixture-password-1";
        var id = Guid.NewGuid();
        var stored = new Avatar {
            Id = id, Username = "session-fixture", Email = "session-fixture@example.invalid", IsActive = true, Version = 1,
            VersionId = Guid.NewGuid(), Verified = DateTime.UtcNow.AddDays(-1),
            Password = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 4),
            VerificationToken = "stored-verification"
        };
        var dna = CreateDna(HyperDriveModes.Legacy);
        dna.OASIS.Security = new SecuritySettings { SecretKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N") };
        var routing = new ProviderManager(null, dna) {
            IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        var provider = CreateActiveProvider();
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(p => p.LoadAvatarByUsername(stored.Username, 0)).Returns(() => new OASISResult<IAvatar>(stored));
        provider.Setup(p => p.LoadAvatarByUsernameAsync(stored.Username, 0)).ReturnsAsync(() => new OASISResult<IAvatar>(stored));
        provider.Setup(p => p.LoadAvatar(id, 0)).Returns(() => new OASISResult<IAvatar>(stored));
        provider.Setup(p => p.LoadAvatarAsync(id, 0)).ReturnsAsync(() => new OASISResult<IAvatar>(stored));
        provider.Setup(p => p.LoadAvatarByRefreshToken(It.IsAny<string>(), 0)).Returns((string token, int version) =>
            stored.RefreshTokens != null && stored.RefreshTokens.Any(t => t.Token == token) ? new OASISResult<IAvatar>(stored) : new OASISResult<IAvatar>());
        provider.Setup(p => p.LoadAvatarByRefreshTokenAsync(It.IsAny<string>(), 0)).ReturnsAsync((string token, int version) =>
            stored.RefreshTokens != null && stored.RefreshTokens.Any(t => t.Token == token) ? new OASISResult<IAvatar>(stored) : new OASISResult<IAvatar>());
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar value) => { stored = (Avatar)value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar value) => { stored = (Avatar)value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        routing.RegisterProvider(provider.Object).Should().BeTrue();
        routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        var manager = new AvatarManager(provider.Object, dna, routing);

        var signedIn = manager.Authenticate(stored.Username, password, "127.0.0.1");
        signedIn.IsError.Should().BeFalse(signedIn.Message);
        signedIn.Result.JwtToken.Should().NotBeNullOrEmpty();
        signedIn.Result.RefreshToken.Should().NotBeNullOrEmpty();
        signedIn.Result.Password.Should().BeNull();
        signedIn.Result.RefreshTokens.Should().BeNull();
        signedIn.Result.VerificationToken.Should().BeNull();
        // The avatar stores only the hash of the refresh token the client got, never the token itself.
        stored.RefreshTokens.Should().Contain(token => token.Token == RefreshCredentialStorage.StoredForm(signedIn.Result.RefreshToken));
        stored.RefreshTokens.Should().NotContain(token => token.Token == signedIn.Result.RefreshToken);
        stored.Password.Should().NotBeNullOrEmpty();

        var refreshed = manager.RefreshToken(signedIn.Result.RefreshToken, "127.0.0.1");
        refreshed.IsError.Should().BeFalse(refreshed.Message);
        refreshed.Result.JwtToken.Should().NotBeNullOrEmpty();
        refreshed.Result.RefreshToken.Should().NotBeNullOrEmpty().And.NotBe(signedIn.Result.RefreshToken);
        refreshed.Result.RefreshTokens.Should().BeNull();
        refreshed.Result.Password.Should().BeNull();
        stored.RefreshTokens.Should().Contain(token => token.Token == RefreshCredentialStorage.StoredForm(refreshed.Result.RefreshToken));
        stored.RefreshTokens.Should().NotContain(token => token.Token == refreshed.Result.RefreshToken);
    }
}
