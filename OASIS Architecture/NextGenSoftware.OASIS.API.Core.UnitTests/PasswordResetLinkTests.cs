using System.Text.RegularExpressions;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// A reset email may only link to an approved reset page: the return address must equal an entry of
/// Email.PasswordResetReturnHosts exactly (https, host case-insensitive, path exact, no user info, port, query or fragment),
/// and the link is that page plus ?token= and nothing else.
/// </summary>
[Xunit.Collection("EmailManager")] // EmailManager is static: these must not run in parallel
public class PasswordResetLinkTests
{
    private const string Oportal = "https://oportal.oasisomniverse.one/reset-password.html";
    private const string Portal = "https://portal.oasisomniverse.one/reset-password.html";
    private const string DefaultPage = PasswordResetRig.DefaultSite + "/reset-password.html";

    /// <summary>Return address and the page the emailed link must use (null: refused), with the DNA default list.</summary>
    public static TheoryData<string?, string?> Addresses => new()
    {
        { null, DefaultPage },
        { "", DefaultPage },
        { "   ", DefaultPage },
        { Oportal, Oportal },
        { Portal, Portal },
        { "https://OPORTAL.OasisOmniverse.one/reset-password.html", Oportal },        // the host is case-insensitive
        { "https://piper.oasisomniverse.one/reset-password", "https://piper.oasisomniverse.one/reset-password" }, // host-only entry
        { "https://oportal.oasisomniverse.one/other-page.html", null },                // another path on an approved host
        { "https://oportal.oasisomniverse.one/", null },
        { "https://oportal.oasisomniverse.one", null },
        { "https://oportal.oasisomniverse.one/reset-password.html/", null },
        { "https://oportal.oasisomniverse.one/Reset-Password.html", null },            // the path is exact
        { "https://oportal.oasisomniverse.one/reset-password.html#/next", null },      // fragment
        { "https://oportal.oasisomniverse.one/reset-password.html#", null },
        { "https://oportal.oasisomniverse.one/#/reset-password", null },
        { "https://oportal.oasisomniverse.one/reset-password.html?next=https://elsewhere.example/", null }, // query
        { "https://oportal.oasisomniverse.one/reset-password.html?", null },
        { "http://oportal.oasisomniverse.one/reset-password.html", null },             // not https
        { "https://oportal.oasisomniverse.one:8443/reset-password.html", null },       // port
        { "https://oportal.oasisomniverse.one:443/reset-password.html", null },
        { "https://user@oportal.oasisomniverse.one/reset-password.html", null },       // user info
        { "https://oportal.oasisomniverse.one@elsewhere.example/reset-password.html", null },
        { "https://oportal.oasisomniverse.one\\@elsewhere.example/reset-password.html", null },
        { "https://oportal.oasisomniverse.one./reset-password.html", null },           // trailing dot
        { "https://\u043Eportal.oasisomniverse.one/reset-password.html", null },        // IDN look-alike (Cyrillic o)
        { "https://xn--portal-5we.oasisomniverse.one/reset-password.html", null },     // punycode
        { "https://oportal%2Eoasisomniverse.one/reset-password.html", null },          // encoded host
        { "https://%6Fportal.oasisomniverse.one/reset-password.html", null },
        { "https://oportal.oasisomniverse.one.elsewhere.example/reset-password.html", null },
        { "https://elsewhere.example/reset-password.html", null },
        { "https://dev.oportal.oasisomniverse.one/reset-password.html", null },        // development only, not in the default
        { "https://portal.example.org/reset-password.html", null },                    // OASISWebSiteURL is not an allowance
        { "//oportal.oasisomniverse.one/reset-password.html", null },
        { "/reset-password.html", null },
        { "javascript:alert(1)", null },
        { "https://piper.oasisomniverse.one.elsewhere.example/reset-password", null },
        // The path must be written in its canonical form: dot segments, escapes and doubled slashes are refused, so the
        // emailed page is always exactly the approved one.
        { "https://oportal.oasisomniverse.one/x/../reset-password.html", null },
        { "https://oportal.oasisomniverse.one/reset-password.html/..", null },
        { "https://oportal.oasisomniverse.one/./reset-password.html", null },
        { "https://oportal.oasisomniverse.one/reset%2Dpassword.html", null },
        { "https://oportal.oasisomniverse.one//reset-password.html", null },
        { "//reset-password.html", null },
        { "https://piper.oasisomniverse.one//reset-password", null },                    // host-only entry: no empty segment either
        { "https://piper.oasisomniverse.one/reset-password//", null },
        { "https://piper.oasisomniverse.one/x/../reset-password", null },
        { "https://piper.oasisomniverse.one/reset%2Dpassword", null },
        // No host as written, whatever the parser makes of the rest.
        { "https:///host", null },
        { "https:///oportal.oasisomniverse.one/reset-password.html", null },
        { "https:///piper.oasisomniverse.one/reset-password", null }
    };

    [Theory, MemberData(nameof(Addresses))]
    public async Task ForgotPasswordAsyncLinksOnlyToAnApprovedPage(string? returnUrl, string? page)
        => await Check(new PasswordResetRig(), true, returnUrl, page);

    [Theory, MemberData(nameof(Addresses))]
    public async Task ForgotPasswordLinksOnlyToAnApprovedPage(string? returnUrl, string? page)
        => await Check(new PasswordResetRig(), false, returnUrl, page);

    [Fact]
    public async Task ResetPagesComeFromTheDNAAsExactUrlsOrHosts()
    {
        void Partner(EmailSettings email) => email.PasswordResetReturnHosts = new() { " https://reset.partner.example/account/reset ", "hosts.partner.example" };

        await Check(new PasswordResetRig(Partner), true, "https://reset.partner.example/account/reset", "https://reset.partner.example/account/reset");
        await Check(new PasswordResetRig(Partner), true, "https://reset.partner.example/account/reset2", null);
        await Check(new PasswordResetRig(Partner), true, "https://reset.partner.example/account", null);
        await Check(new PasswordResetRig(Partner), true, "https://hosts.partner.example/any/page", "https://hosts.partner.example/any/page");
        await Check(new PasswordResetRig(Partner), true, Oportal, null);
        await Check(new PasswordResetRig(Partner), true, null, DefaultPage);
    }

    [Theory]
    [InlineData("http://reset.partner.example/reset")]
    [InlineData("https://reset.partner.example/reset?step=1")]
    [InlineData("https://reset.partner.example/reset#step")]
    [InlineData("https://reset.partner.example:8443/reset")]
    [InlineData("https://someone@reset.partner.example/reset")]
    public async Task AnEntryThatIsNotAPlainHttpsPageNeverMatches(string entry)
        => await Check(new PasswordResetRig(email => email.PasswordResetReturnHosts = new() { entry }), true, "https://reset.partner.example/reset", null);

    [Fact]
    public async Task WithNoListOnlyTheDefaultPageIsUsed()
    {
        await Check(new PasswordResetRig(email => email.PasswordResetReturnHosts = null), true, Oportal, null);
        await Check(new PasswordResetRig(email => email.PasswordResetReturnHosts = null), true, null, DefaultPage);
    }

    [Fact]
    public void TheDefaultListIsTheTwoPortalPagesAndThePIPERHost()
        => Assert.Equal(new[] { Oportal, Portal, "piper.oasisomniverse.one" }, new EmailSettings().PasswordResetReturnHosts);

    [Theory]
    [InlineData("https://reset.partner.example/reset'><a href='https://elsewhere.example/steal")]
    [InlineData("https://reset.partner.example/reset\"><a href=\"https://elsewhere.example/steal")]
    [InlineData("https://reset.partner.example/reset<a href=https://elsewhere.example/steal>")]
    public void ResetEmailLinksStayOnTheApprovedPageWhateverTheReturnAddressContains(string returnUrl)
    {
        var rig = new PasswordResetRig(email => email.PasswordResetReturnHosts = new() { "reset.partner.example" });

        // A return address whose path is not written in its canonical form is refused outright ...
        Assert.False(rig.Manager.TryGetPermittedResetReturnUri(returnUrl, out _));

        // ... and the email for any page still keeps every character of the link inside its attribute.
        string html = rig.Manager.BuildPasswordResetEmailHtml("tok'en<>&", new Uri(returnUrl));

        // The email has exactly its two reset links, and both stay on the approved page.
        Assert.Equal(2, Regex.Matches(html, @"<a\s", RegexOptions.IgnoreCase).Count);
        var hrefs = Regex.Matches(html, "href='([^']*)'").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, hrefs.Count);
        Assert.All(hrefs, href => Assert.StartsWith("https://reset.partner.example/", href));
        Assert.All(hrefs, href => Assert.EndsWith("?token=tok%27en%3C%3E%26", href));
    }

    [Fact]
    public void TheLinkIsThePagePlusTheTokenAndNothingElse()
    {
        Assert.Equal(DefaultPage + "?token=abc", AvatarManager.BuildPasswordResetLink(new Uri(DefaultPage), "abc"));
        Assert.Equal(Oportal + "?token=a%20b%26c%3D", AvatarManager.BuildPasswordResetLink(new Uri(Oportal), "a b&c="));
        Assert.Equal("https://reset.partner.example/reset?token=abc",
            AvatarManager.BuildPasswordResetLink(new Uri("https://reset.partner.example/reset?step=1#next"), "abc"));
    }

    private static async Task Check(PasswordResetRig rig, bool useAsync, string? returnUrl, string? page)
    {
        var reply = await rig.ForgotAsync(useAsync, PasswordResetRig.Email, returnUrl);

        if (page == null)
        {
            Assert.True(reply.IsError, $"{returnUrl} was accepted");
            Assert.Equal(PasswordResetRig.UnapprovedReturnUrlMessage, reply.Message);
            Assert.Empty(rig.Mails);
            Assert.Null(rig.Stored.ResetToken);
            return;
        }

        Assert.False(reply.IsError, $"{returnUrl}: {reply.Message}");
        Assert.Single(rig.Mails);
        string token = PasswordResetRig.TokenFrom(rig.Mails[0].Html);
        Assert.All(PasswordResetRig.LinksFrom(rig.Mails[0].Html), link => Assert.Equal(page + "?token=" + Uri.EscapeDataString(token), link));
    }
}
