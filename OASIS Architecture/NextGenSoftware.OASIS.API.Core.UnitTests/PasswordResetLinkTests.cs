using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A reset email may only link to a page on one of our own origins.</summary>
public class PasswordResetLinkTests
{
    public static TheoryData<string, bool> Addresses => new()
    {
        { null, true },
        { "", true },
        { "https://oportal.oasisomniverse.one/reset-password.html", true },
        { "https://dev.oportal.oasisomniverse.one/reset-password.html", true },
        { "https://portal.example.org/reset-password.html", true },          // OASISWebSiteURL in this fixture
        { "https://attacker.example/reset-password.html", false },
        { "https://oportal.oasisomniverse.one.attacker.example/", false },
        { "https://oportal.oasisomniverse.one@attacker.example/", false },
        { "https://user@oportal.oasisomniverse.one/", false },
        { "http://oportal.oasisomniverse.one/reset-password.html", false },
        { "https://oportal.oasisomniverse.one:8443/reset-password.html", false },
        { "//attacker.example/reset-password.html", false },
        { "/reset-password.html", false },
        { "javascript:alert(1)", false },
        { "https://oportal.oasisomniverse.one\\@attacker.example/", false },
        { "https://oportal.oasisomniverse.one/reset-password.html?next=https://attacker.example/", false },
        { "https://oportal.oasisomniverse.one/#/reset-password", true },
        { "https://piper.oasisomniverse.one/reset-password", true },          // PIPER keeps its own reset page
        { "https://piper.oasisomniverse.one.attacker.example/reset-password", false }
    };

    [Theory, MemberData(nameof(Addresses))]
    public async Task ForgotPasswordAsyncCreatesATokenOnlyForOurOwnPages(string returnUrl, bool allowed)
    {
        var (manager, saved) = Create();
        Check(await manager.ForgotPasswordAsync("victim@example.org", ProviderType.Default, returnUrl), saved(), allowed);
    }

    [Theory, MemberData(nameof(Addresses))]
    public void ForgotPasswordCreatesATokenOnlyForOurOwnPages(string returnUrl, bool allowed)
    {
        var (manager, saved) = Create();
        Check(manager.ForgotPassword("victim@example.org", ProviderType.Default, returnUrl), saved(), allowed);
    }

    [Fact]
    public void ResetReturnHostsComeFromTheDNA()
    {
        void Partner(EmailSettings email) => email.PasswordResetReturnHosts = new() { " reset.partner.example " };

        var (manager, saved) = Create(Partner);
        Check(manager.ForgotPassword("victim@example.org", ProviderType.Default, "https://reset.partner.example/reset"), saved(), true);

        (manager, saved) = Create(Partner);
        Check(manager.ForgotPassword("victim@example.org", ProviderType.Default, "https://oportal.oasisomniverse.one/reset-password.html"), saved(), false);

        (manager, saved) = Create(email => email.PasswordResetReturnHosts = null);
        Check(manager.ForgotPassword("victim@example.org", ProviderType.Default, "https://portal.example.org/reset-password.html"), saved(), true);

        (manager, saved) = Create(email => email.PasswordResetReturnHosts = null);
        Check(manager.ForgotPassword("victim@example.org", ProviderType.Default, "https://piper.oasisomniverse.one/reset-password"), saved(), false);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task PasswordResetEndsEarlierSessions(bool useAsync)
    {
        var (manager, saved) = Create();
        var result = useAsync ? await manager.ResetPasswordAsync("reset-token", null, "a-new-password")
            : manager.ResetPassword("reset-token", null, "a-new-password");
        Assert.False(result.IsError, result.Message);
        Assert.Null(saved().ResetToken);
        Assert.All(saved().RefreshTokens, token => Assert.False(token.IsActive));
        Assert.True(saved().MetaData.ContainsKey("oasis_session_revoked_before_utc"));
    }

    [Theory]
    [InlineData("https://oportal.oasisomniverse.one/reset'><a href='https://attacker.example/steal")]
    [InlineData("https://oportal.oasisomniverse.one/reset\"><a href=\"https://attacker.example/steal")]
    [InlineData("https://oportal.oasisomniverse.one/reset<a href=https://attacker.example/steal>")]
    public void ResetEmailLinksStayOnTheApprovedPageWhateverTheReturnAddressContains(string returnUrl)
    {
        var (manager, _) = Create();
        Assert.True(manager.TryGetPermittedResetReturnUri(returnUrl, out var returnUri));

        string html = manager.BuildPasswordResetEmailHtml(
            new Avatar { Id = Guid.NewGuid(), Email = "victim@example.org", ResetToken = "tok'en<>&" }, returnUri);

        // The email has exactly its two reset links, and both stay on the approved page.
        Assert.Equal(2, Regex.Matches(html, @"<a\s", RegexOptions.IgnoreCase).Count);
        var hrefs = Regex.Matches(html, "href='([^']*)'").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, hrefs.Count);
        Assert.All(hrefs, href => Assert.StartsWith("https://oportal.oasisomniverse.one/", href));
        Assert.All(hrefs, href => Assert.EndsWith("?token=tok%27en%3C%3E%26", href));
    }

    [Fact]
    public void ResetLinkKeepsTheApprovedPageOrFallsBackToTheOASISResetPage()
    {
        Assert.Equal("https://portal.example.org/reset-password.html?token=abc",
            AvatarManager.BuildPasswordResetLink(null, "https://portal.example.org", "abc"));
        Assert.Equal("https://oportal.oasisomniverse.one/#/reset-password?token=abc",
            AvatarManager.BuildPasswordResetLink(new Uri("https://oportal.oasisomniverse.one/#/reset-password"), "https://portal.example.org", "abc"));
    }

    private static void Check(OASISResult<string> result, IAvatar saved, bool allowed)
    {
        Assert.True(allowed != result.IsError, result.Message);
        if (allowed) Assert.False(string.IsNullOrEmpty(saved?.ResetToken));
        else Assert.Null(saved);
    }

    private static (AvatarManager, Func<IAvatar>) Create(Action<EmailSettings> configureEmail = null)
    {
        IAvatar saved = null;
        var id = Guid.NewGuid();
        OASISResult<IAvatar> Load() => new(new Avatar
            { Id = id, Email = "victim@example.org", Username = "victim", AvatarType = new EnumValue<AvatarType>(AvatarType.User),
              ResetToken = null, ResetTokenExpires = DateTime.UtcNow.AddHours(1), RefreshTokens = new() { new RefreshToken
                  { Token = "earlier-session", Created = DateTime.UtcNow.AddHours(-1), Expires = DateTime.UtcNow.AddDays(1) } } }) { IsLoaded = true };
        OASISResult<IAvatar> Save(IAvatar avatar) { saved = avatar; return new(avatar) { IsSaved = true }; }
        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns(Load);
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Load);
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(Load);
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(Load);
        provider.Setup(p => p.LoadAvatarByResetToken(It.IsAny<string>(), It.IsAny<int>())).Returns(Load);
        provider.Setup(p => p.LoadAvatarByResetTokenAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Load);
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar a) => Save(a));
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar a) => Save(a));

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Email = new EmailSettings { DisableAllEmails = true, OASISWebSiteURL = "https://portal.example.org/#" };
        configureEmail?.Invoke(dna.OASIS.Email);
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        EmailManager.Initialize(dna);
        return (new AvatarManager(provider.Object, dna, routing), () => saved);
    }
}
