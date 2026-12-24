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

    private AvatarManager CreateManager(EncryptionSettings passwords = null)
    {
        OASISResult<IAvatar> Found() => _stored == null ? new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound } : new OASISResult<IAvatar>(_stored) { IsLoaded = true };
        OASISResult<IAvatar> Match(Func<IAvatar, bool> predicate) => _stored != null && predicate(_stored) ? new OASISResult<IAvatar>(_stored) { IsLoaded = true } : new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound };
        OASISResult<IAvatar> Save(IAvatar avatar)
        {
            if (_refuseSave != null && _refuseSave()) return new OASISResult<IAvatar> { IsError = true, ErrorCode = StorageLifecycleConflictException.ErrorCode, Message = "The account changed." };
            _stored = avatar;
            return new OASISResult<IAvatar>(avatar) { IsSaved = true };
        }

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
        dna.OASIS.Security = new SecuritySettings { SecretKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), AvatarPassword = passwords ?? new EncryptionSettings { BCryptEncryptionEnabled = true } };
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

    private Func<bool> _refuseSave;

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ASignInThatMeetsAChangeMadeAtTheSameMomentLoadsTheAccountAndChecksThePasswordAgain(bool sync, bool passwordChanged)
    {
        var manager = CreateManager();
        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow@example.invalid", "registered-password-1", "flowtester", AvatarType.User, OASISType.OASISAPIREST, callerIsWizard: false);
        Assert.False(manager.VerifyEmail(registered.Result.VerificationToken).IsError);
        string newer = PasswordEncryptionHelper.HashPassword("changed-password-2", null);
        int refused = 0;
        _refuseSave = () =>
        {
            if (refused++ > 0) return false;
            if (passwordChanged) _stored.Password = newer;
            return true;
        };

        var signedIn = sync ? manager.Authenticate("flowtester", "registered-password-1", "127.0.0.1")
            : await manager.AuthenticateAsync("flowtester", "registered-password-1", "127.0.0.1");

        Assert.Equal(passwordChanged, signedIn.IsError);
        if (passwordChanged) Assert.Equal(newer, _stored.Password);
    }

    [Theory]
    [InlineData("qpq:AAAA", null, null, "OASIS.Security.AvatarPassword.QuantumEncryptionKey")]
    [InlineData("r256:AAAA", null, null, "OASIS.Security.AvatarPassword.Rijndael256Key")]
    [InlineData("r256:AAAA", "set", null, null)]
    [InlineData("$2a$04$abc", null, null, null)]
    public void AStoredPasswordThatNeedsAnUnsetKeyNamesTheSetting(string stored, string rijndael, string quantum, string expected)
        => Assert.Equal(expected, PasswordEncryptionHelper.MissingKeySetting(stored,
            new EncryptionSettings { Rijndael256Key = rijndael, QuantumEncryptionKey = quantum }));

    private static EncryptionSettings EveryLayerOff(string key = null) => new()
    {
        BCryptEncryptionEnabled = false, Rijndael256EncryptionEnabled = false, QuantumEncryptionEnabled = false,
        Rijndael256Key = key, QuantumEncryptionKey = key
    };

    private void AssertStoredAsBCrypt(string password, string step)
    {
        Assert.True(_stored.Password != password, step + ": stored as typed");
        Assert.Matches(@"\A\$2[abxy]\$\d{2}\$[./A-Za-z0-9]{53}\z", _stored.Password);
    }

    private static async Task AssertSignsIn(AvatarManager manager, string password, string step)
    {
        var signedIn = await manager.AuthenticateAsync("flowtester", password, "127.0.0.1");
        Assert.False(signedIn.IsError, step + ": " + signedIn.Message);
    }

    [Fact]
    public async Task WithEveryPasswordLayerOffEveryPathStillStoresABCryptHash()
    {
        var manager = CreateManager(EveryLayerOff());

        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow@example.invalid", "registered-password-1", "flowtester", AvatarType.User, OASISType.OASISAPIREST, callerIsWizard: true);
        Assert.False(registered.IsError, registered.Message);
        AssertStoredAsBCrypt("registered-password-1", "register");
        Assert.False(manager.VerifyEmail(registered.Result.VerificationToken).IsError);
        await AssertSignsIn(manager, "registered-password-1", "register");

        var changed = await manager.ChangePasswordAsync(_stored.Id, "registered-password-1", "changed-password-2", DateTime.UtcNow);
        Assert.False(changed.IsError, changed.Message);
        AssertStoredAsBCrypt("changed-password-2", "change password");
        await AssertSignsIn(manager, "changed-password-2", "change password");

        Assert.False((await manager.ForgotPasswordAsync("flow@example.invalid")).IsError);
        var reset = await manager.ResetPasswordAsync(PasswordResetRig.TokenFrom(_resetMail), null, "reset-password-3");
        Assert.False(reset.IsError, reset.Message);
        AssertStoredAsBCrypt("reset-password-3", "reset");
        await AssertSignsIn(manager, "reset-password-3", "reset");

        // What an admin edit, an import or the STAR CLI does: a whole-avatar save carrying a password as typed.
        var loaded = await manager.LoadAvatarAsync(_stored.Id, false, false);
        loaded.Result.Password = "saved-password-4";
        var saved = await manager.SaveAvatarAsync(loaded.Result);
        Assert.False(saved.IsError, saved.Message);
        AssertStoredAsBCrypt("saved-password-4", "save");
        await AssertSignsIn(manager, "saved-password-4", "save");
    }

    public static TheoryData<bool, bool, bool, bool> LayerChanges()
    {
        var data = new TheoryData<bool, bool, bool, bool>();
        for (int i = 0; i < 16; i++)
            data.Add((i & 1) != 0, (i & 2) != 0, (i & 4) != 0, (i & 8) != 0);
        return data;
    }

    // Saved under one combination of the optional layers, signed in under another, with both keys still configured.
    [Theory]
    [MemberData(nameof(LayerChanges))]
    public async Task AfterAnyLayerChangeAWrongPasswordFailsAndTheRightOneIsSavedInTheCurrentFormat(
        bool wasRijndael, bool wasQuantum, bool isRijndael, bool isQuantum)
    {
        EncryptionSettings Layers(bool rijndael, bool quantum) => new()
        {
            BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = rijndael, QuantumEncryptionEnabled = quantum,
            Rijndael256Key = "rijndael-test-key", QuantumEncryptionKey = "quantum-test-key"
        };
        var manager = CreateManager(Layers(isRijndael, isQuantum));
        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow@example.invalid", "registered-password-1", "flowtester", AvatarType.User, OASISType.OASISAPIREST, callerIsWizard: false);
        Assert.False(manager.VerifyEmail(registered.Result.VerificationToken).IsError);
        string old = PasswordEncryptionHelper.HashPassword("registered-password-1", Layers(wasRijndael, wasQuantum));
        _stored.Password = old;

        Assert.True((await manager.AuthenticateAsync("flowtester", "not-the-password", "127.0.0.1")).IsError);
        Assert.Equal(old, _stored.Password);

        await AssertSignsIn(manager, "registered-password-1", "first sign-in");
        bool unchanged = wasRijndael == isRijndael && wasQuantum == isQuantum;
        Assert.Equal(unchanged, old == _stored.Password);
        Assert.Equal(isQuantum, _stored.Password.StartsWith("qpq:"));
        Assert.Equal(isRijndael && !isQuantum, _stored.Password.StartsWith("r256:"));
        Assert.True(PasswordEncryptionHelper.VerifyPassword("registered-password-1", _stored.Password, Layers(isRijndael, isQuantum), out bool again));
        Assert.False(again);
        Assert.True((await manager.AuthenticateAsync("flowtester", "not-the-password", "127.0.0.1")).IsError);
    }

    [Fact]
    public async Task AnAccountStoredAsTypedUnderTheOldSettingsStillSignsInAndIsThenHashed()
    {
        var manager = CreateManager(EveryLayerOff());
        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow@example.invalid", "registered-password-1", "flowtester", AvatarType.User, OASISType.OASISAPIREST, callerIsWizard: true);
        Assert.False(manager.VerifyEmail(registered.Result.VerificationToken).IsError);
        _stored.Password = "old-plain-password"; // as a save with every layer off used to leave it

        await AssertSignsIn(manager, "old-plain-password", "old account");

        AssertStoredAsBCrypt("old-plain-password", "old account");
        await AssertSignsIn(manager, "old-plain-password", "old account again");
    }

    [Fact]
    public async Task AnAccountStoredWithLayersThatWereSinceTurnedOffStillSignsIn()
    {
        const string key = "fixture-layer-key";
        var manager = CreateManager(EveryLayerOff(key)); // the layers are off now, their keys are still configured
        var registered = await manager.RegisterAsync("Mx", "Flow", "Tester", "flow@example.invalid", "registered-password-1", "flowtester", AvatarType.User, OASISType.OASISAPIREST, callerIsWizard: true);
        Assert.False(manager.VerifyEmail(registered.Result.VerificationToken).IsError);
        _stored.Password = PasswordEncryptionHelper.HashPassword("layered-password", new EncryptionSettings
        {
            BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = true, Rijndael256Key = key,
            QuantumEncryptionEnabled = true, QuantumEncryptionKey = key
        });

        await AssertSignsIn(manager, "layered-password", "layered account");
        Assert.True((await manager.AuthenticateAsync("flowtester", "wrong-password", "127.0.0.1")).IsError);
    }
}
