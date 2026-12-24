using System;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// The whole account lifecycle through the real AvatarManager against an in-memory store, with the DNA defaults (every auth
/// detail hidden): register (the token is returned because no email can go out), verify the email, sign in, refresh the
/// session, forget and reset the password (with the token from the email), and sign in with the new password. Every reply to the caller is hidden, the stored
/// avatar keeps its credentials, and each step still finds what it needs.
/// </summary>
public class AvatarAccountFlowTests
{
    private IAvatar _stored;
    private string _resetMail;

    private AvatarManager CreateManager()
    {
        OASISResult<IAvatar> Found() => _stored == null ? new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound } : new OASISResult<IAvatar>(_stored) { IsLoaded = true };
        OASISResult<IAvatar> Match(Func<IAvatar, bool> predicate) => _stored != null && predicate(_stored) ? new OASISResult<IAvatar>(_stored) { IsLoaded = true } : new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound };
        OASISResult<IAvatar> Save(IAvatar avatar) { _stored = avatar; return new OASISResult<IAvatar>(avatar) { IsSaved = true }; }

        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns(Found);
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Found);
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns(Found);
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Found);
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(Found);
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(Found);
        provider.Setup(p => p.LoadAvatarByVerificationToken(It.IsAny<string>(), It.IsAny<int>())).Returns((string token, int v) => Match(a => a.VerificationToken == token));
        provider.Setup(p => p.LoadAvatarByVerificationTokenAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string token, int v) => Match(a => a.VerificationToken == token));
        provider.Setup(p => p.LoadAvatarByResetToken(It.IsAny<string>(), It.IsAny<int>())).Returns((string token, int v) => Match(a => a.ResetToken == token));
        provider.Setup(p => p.LoadAvatarByResetTokenAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string token, int v) => Match(a => a.ResetToken == token));
        provider.Setup(p => p.LoadAvatarByRefreshToken(It.IsAny<string>(), It.IsAny<int>())).Returns((string token, int v) => Match(a => a.RefreshTokens != null && a.RefreshTokens.Any(t => t.Token == token)));
        provider.Setup(p => p.LoadAvatarByRefreshTokenAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string token, int v) => Match(a => a.RefreshTokens != null && a.RefreshTokens.Any(t => t.Token == token)));
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar a) => Save(a));
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar a) => Save(a));
        provider.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security = new SecuritySettings { SecretKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), AvatarPassword = new EncryptionSettings { BCryptEncryptionEnabled = true } };
        dna.OASIS.Email = new EmailSettings { DisableAllEmails = true, OASISWebSiteURL = "https://portal.example.org/#" };
        var routing = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        EmailManager.Initialize(dna);
        // The forgot-password work runs inline here, and the reset email is captured: only the account holder gets the token.
        return new AvatarManager(provider.Object, dna, routing)
        {
            RunPasswordResetWork = work => work(),
            SendPasswordResetMail = (to, subject, html) => { _resetMail = html; return Task.CompletedTask; }
        };
    }

    private static void AssertHidden(IAvatar reply, string step)
    {
        Assert.True(reply != null, step);
        Assert.True(reply.Password == null, step + ": password");
        Assert.True(reply.RefreshTokens == null, step + ": refresh tokens");
        Assert.True(reply.ProviderWallets == null || reply.ProviderWallets.Values.SelectMany(w => w).All(w => w.PrivateKey == null && w.SecretRecoveryPhrase == null), step + ": wallet keys");
    }

    [Fact]
    public async Task RegisterVerifySignInRefreshAndResetStillWorkWithEveryAuthDetailHidden()
    {
        var manager = CreateManager();
        const string password = "fixture-password-1";

        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow@example.invalid", password, "flowtester", AvatarType.User, OASISType.OASISAPIREST, callerIsWizard: true);
        Assert.False(registered.IsError, registered.Message);
        AssertHidden(registered.Result, "register");
        Assert.False(string.IsNullOrEmpty(registered.Result.VerificationToken));          // a Wizard caller gets the token
        Assert.Equal(_stored.VerificationToken, registered.Result.VerificationToken);
        Assert.False(string.IsNullOrEmpty(_stored.Password));                              // the stored avatar keeps its hash
        string verificationToken = registered.Result.VerificationToken;

        var verified = manager.VerifyEmail(verificationToken);
        Assert.False(verified.IsError, verified.Message);
        Assert.NotNull(_stored.Verified);
        Assert.Null(_stored.VerificationToken);

        var signedIn = await manager.AuthenticateAsync("flowtester", password, "127.0.0.1");
        Assert.False(signedIn.IsError, signedIn.Message);
        AssertHidden(signedIn.Result, "authenticate");
        Assert.False(string.IsNullOrEmpty(signedIn.Result.JwtToken));
        Assert.False(string.IsNullOrEmpty(signedIn.Result.RefreshToken));
        // The avatar stores only the hash of the refresh token the client got, never the token itself.
        Assert.Contains(_stored.RefreshTokens, t => t.Token == RefreshCredentialStorage.StoredForm(signedIn.Result.RefreshToken));
        Assert.DoesNotContain(_stored.RefreshTokens, t => t.Token == signedIn.Result.RefreshToken);

        var refreshed = manager.RefreshToken(signedIn.Result.RefreshToken, "127.0.0.1");
        Assert.False(refreshed.IsError, refreshed.Message);
        AssertHidden(refreshed.Result, "refresh");
        Assert.False(string.IsNullOrEmpty(refreshed.Result.JwtToken));
        Assert.False(string.IsNullOrEmpty(refreshed.Result.RefreshToken));

        var forgot = await manager.ForgotPasswordAsync("flow@example.invalid");
        Assert.False(forgot.IsError, forgot.Message);
        Assert.False(string.IsNullOrEmpty(_stored.ResetToken));
        string resetToken = PasswordResetRig.TokenFrom(_resetMail);
        Assert.Equal(PasswordResetRig.Sha256Hex(resetToken), _stored.ResetToken);         // only the hash is stored

        var reset = await manager.ResetPasswordAsync(resetToken, null, "a-new-password-2");
        Assert.False(reset.IsError, reset.Message);
        Assert.Null(_stored.ResetToken);

        Assert.True((await manager.AuthenticateAsync("flowtester", password, "127.0.0.1")).IsError);
        var again = await manager.AuthenticateAsync("flowtester", "a-new-password-2", "127.0.0.1");
        Assert.False(again.IsError, again.Message);
        AssertHidden(again.Result, "authenticate after reset");
    }

    [Fact]
    public async Task ASessionSaysWhenThePersonSignedInAndARefreshKeepsThatTime()
    {
        var manager = CreateManager();
        const string password = "fixture-password-1";
        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow3@example.invalid", password, "flowtester3", AvatarType.User, OASISType.OASISAPIREST, callerIsWizard: true);
        Assert.False(manager.VerifyEmail(registered.Result.VerificationToken).IsError);

        var signedIn = await manager.AuthenticateAsync("flowtester3", password, "127.0.0.1");
        Assert.False(signedIn.IsError, signedIn.Message);
        long signInTime = AuthTime(signedIn.Result.JwtToken);
        Assert.InRange(signInTime, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1);

        // A changed time no longer matches the stored hash.
        string token = signedIn.Result.RefreshToken;
        string changed = token.Substring(0, token.LastIndexOf('~') + 1) + (signInTime + 3600);
        Assert.True(manager.RefreshToken(changed, "127.0.0.1").IsError);

        await Task.Delay(1100);
        var refreshed = manager.RefreshToken(token, "127.0.0.1");
        Assert.False(refreshed.IsError, refreshed.Message);
        Assert.Equal(signInTime, AuthTime(refreshed.Result.JwtToken));
        await Task.Delay(1100);
        var again = manager.RefreshToken(refreshed.Result.RefreshToken, "127.0.0.1");
        Assert.Equal(signInTime, AuthTime(again.Result.JwtToken));
    }

    private static long AuthTime(string jwt)
        => long.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(jwt).Claims.Single(c => c.Type == "auth_time").Value);

    [Fact]
    public async Task AnOrdinaryCallerRegistrationWithTheEmailSentHidesTheToken()
    {
        var manager = CreateManager();
        // The same registration without the Wizard flag: no email can be sent in a test, so Core keeps the token for the
        // in-process caller, and the caller (here the API route) decides whether to show it; Core itself returns it only
        // because no email went out.
        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow2@example.invalid", "fixture-password-1", "flowtester2", AvatarType.User, OASISType.OASISAPIREST);
        Assert.False(registered.IsError, registered.Message);
        AssertHidden(registered.Result, "register");
        Assert.False(string.IsNullOrEmpty(_stored.VerificationToken));

        // The route narrows it for a caller who may not have it, and the stored avatar is unchanged.
        var narrowed = manager.HideAuthDetails(registered.Result, hideVerificationToken: true);
        Assert.Null(narrowed.VerificationToken);
        Assert.False(string.IsNullOrEmpty(_stored.VerificationToken));
    }
}
