using System.Linq;
using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Security.Mfa;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class KarmaRequestRulesTests
{
    private static Func<Guid, Task<OASISResult<Dictionary<string, object>>>> Privacy(object? showKarma) =>
        _ => Task.FromResult(new OASISResult<Dictionary<string, object>> { Result = showKarma == null ? new() : new() { ["showKarma"] = showKarma } });

    [Fact]
    public async Task AnAvatarThatHidesItsKarmaShowsItToNoOneElse()
    {
        (await KarmaRequestRules.IsHiddenFromAsync(Guid.NewGuid(), Guid.NewGuid(), false, Privacy(false))).Should().BeTrue();
        (await KarmaRequestRules.IsHiddenFromAsync(Guid.NewGuid(), Guid.NewGuid(), false, Privacy("false"))).Should().BeTrue();
    }

    [Fact]
    public async Task KarmaIsShownByDefaultAndToItsOwnerAndToWizards()
    {
        var owner = Guid.NewGuid();
        (await KarmaRequestRules.IsHiddenFromAsync(owner, Guid.NewGuid(), false, Privacy(true))).Should().BeFalse();
        (await KarmaRequestRules.IsHiddenFromAsync(owner, Guid.NewGuid(), false, Privacy(null))).Should().BeFalse();
        (await KarmaRequestRules.IsHiddenFromAsync(owner, owner, false, Privacy(false))).Should().BeFalse();
        (await KarmaRequestRules.IsHiddenFromAsync(owner, Guid.NewGuid(), true, Privacy(false))).Should().BeFalse();
    }

    [Fact]
    public void KarmaSourceTextIsBounded()
    {
        KarmaRequestRules.Check(new AddRemoveKarmaToAvatarRequest { KaramSourceTitle = new string('t', 201) }).Should().NotBeNull();
        KarmaRequestRules.Check(new AddRemoveKarmaToAvatarRequest { KarmaSourceDesc = new string('d', 2001) }).Should().NotBeNull();
        KarmaRequestRules.Check(new AddRemoveKarmaToAvatarRequest { KaramSourceTitle = "Game", KarmaSourceDesc = "Finished a quest" }).Should().BeNull();
    }

    [Fact]
    public void TheLedgerIsReadInPagesNewestFirst()
    {
        var all = Enumerable.Range(1, 1000).ToList();
        KarmaRequestRules.Page(all, null, 0).Should().HaveCount(KarmaRequestRules.DefaultPageSize).And.StartWith(1000);
        KarmaRequestRules.Page(all, 5000, 0).Should().HaveCount(KarmaRequestRules.MaxPageSize);
        KarmaRequestRules.Page(all, 10, 10).Should().Equal(Enumerable.Range(981, 10).Reverse());
    }
}

public sealed class AvatarSettingsRulesTests
{
    private static MfaService Mfa(bool enabledByService, bool enrolled)
    {
        var store = new Mock<IMfaStore>();
        store.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(enrolled ? new MfaRecord { Enabled = true } : null);
        return new MfaService(() => new MfaSettings { Enabled = enabledByService }, store.Object, "unit-secret");
    }

    [Fact]
    public async Task RequireTwoFactorCannotBeStoredForAnAvatarWithNoSecondFactor()
    {
        var settings = new Dictionary<string, object> { ["requireTwoFactor"] = true, ["theme"] = "dark" };
        var problem = await AvatarSettingsRules.CheckTwoFactorEntryAsync(settings, Mfa(true, false), Guid.NewGuid());
        problem.Should().NotBeNull();
        settings.Should().NotContainKey("requireTwoFactor");
        settings.Should().ContainKey("theme");
    }

    [Fact]
    public async Task RequireTwoFactorMatchingTheRealStateIsAcceptedButNeverStored()
    {
        var settings = new Dictionary<string, object> { ["requireTwoFactor"] = true };
        (await AvatarSettingsRules.CheckTwoFactorEntryAsync(settings, Mfa(true, true), Guid.NewGuid())).Should().BeNull();
        settings.Should().BeEmpty();
    }

    [Fact]
    public async Task TurningTwoFactorOffThroughSettingsIsRefusedWhileItIsEnforced()
    {
        var settings = new Dictionary<string, object> { ["requireTwoFactor"] = false };
        (await AvatarSettingsRules.CheckTwoFactorEntryAsync(settings, Mfa(true, true), Guid.NewGuid())).Should().NotBeNull();
    }

    [Fact]
    public async Task TwoFactorIsNotEnforcedWhenTheServiceDoesNotEnforceIt()
    {
        (await AvatarSettingsRules.TwoFactorIsEnforcedAsync(Mfa(false, true), Guid.NewGuid())).Should().BeFalse();
        (await AvatarSettingsRules.TwoFactorIsEnforcedAsync(Mfa(true, true), Guid.NewGuid())).Should().BeTrue();
    }

    [Fact]
    public void ProfileUpdatesTouchOnlyTheNamedFieldsAndLeaveCredentialsAlone()
    {
        var avatar = new Mock<IAvatar>(); avatar.SetupAllProperties();
        avatar.Object.FirstName = "Ada"; avatar.Object.LastName = "Lovelace"; avatar.Object.Title = "Countess";
        var tokens = new List<NextGenSoftware.OASIS.API.Core.Objects.RefreshToken> { new NextGenSoftware.OASIS.API.Core.Objects.RefreshToken { Token = "t1" } };
        avatar.Setup(a => a.RefreshTokens).Returns(tokens);
        var changed = AvatarSettingsRules.ApplyProfileFields(avatar.Object, new Dictionary<string, object> { ["firstName"] = "Augusta", ["lastName"] = "Lovelace", ["refreshTokens"] = "x" });
        changed.Should().Equal("firstName");
        avatar.Object.RefreshTokens.Should().BeSameAs(tokens).And.HaveCount(1);
    }

    [Fact]
    public void ARequestThatChangesNothingSavesNothing()
    {
        var avatar = new Mock<IAvatar>(); avatar.SetupAllProperties(); avatar.Object.FirstName = "Ada";
        AvatarSettingsRules.ApplyProfileFields(avatar.Object, new Dictionary<string, object> { ["firstName"] = "Ada" }).Should().BeEmpty();
    }

    [Fact]
    public void AnOversizedNameIsRefused()
    {
        var avatar = new Mock<IAvatar>(); avatar.SetupAllProperties();
        Assert.Throws<ArgumentException>(() => AvatarSettingsRules.ApplyProfileFields(avatar.Object, new Dictionary<string, object> { ["firstName"] = new string('x', 101) }));
    }
}
