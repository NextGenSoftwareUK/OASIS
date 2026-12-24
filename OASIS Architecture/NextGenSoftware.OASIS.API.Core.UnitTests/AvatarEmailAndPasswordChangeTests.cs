using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Email change (confirmed through the new address) and password change (current password and a recent sign-in).</summary>
[Xunit.Collection("EmailManager")] // EmailManager is static: these must not run in parallel
public sealed class AvatarEmailAndPasswordChangeTests
{
    private static string Meta(PasswordResetRig rig, string key)
        => rig.Stored.MetaData != null && rig.Stored.MetaData.TryGetValue(key, out var v) ? v?.ToString() ?? string.Empty : string.Empty;

    [Fact]
    public async Task AnEmailChangeNeedsTheCurrentPassword()
    {
        var rig = new PasswordResetRig();
        var result = await rig.Manager.RequestEmailChangeAsync(rig.AvatarId, "wrong-password", "new@example.org");
        Assert.True(result.IsError);
        Assert.Equal(PasswordResetRig.Email, rig.Stored.Email);
        Assert.Equal(string.Empty, Meta(rig, AvatarManager.PendingEmailKey));
    }

    [Fact]
    public async Task AnEmailChangeIsOnlyAppliedWhenTheCodeFromTheNewAddressIsConfirmed()
    {
        var rig = new PasswordResetRig();

        var requested = await rig.Manager.RequestEmailChangeAsync(rig.AvatarId, PasswordResetRig.Password, "new@example.org");
        Assert.False(requested.IsError, requested.Message);
        Assert.Equal(PasswordResetRig.Email, rig.Stored.Email); // not yet
        Assert.Equal("new@example.org", rig.Mails[^1].To);
        string token = System.Text.RegularExpressions.Regex.Match(rig.Mails[^1].Html, "<b>(.+?)</b>").Groups[1].Value;
        Assert.DoesNotContain(token, Meta(rig, AvatarManager.PendingEmailTokenHashKey)); // only the hash is stored

        Assert.True((await rig.Manager.ConfirmEmailChangeAsync(rig.AvatarId, "not-the-code")).IsError);
        Assert.Equal(PasswordResetRig.Email, rig.Stored.Email);

        var confirmed = await rig.Manager.ConfirmEmailChangeAsync(rig.AvatarId, token);
        Assert.False(confirmed.IsError, confirmed.Message);
        Assert.Equal("new@example.org", rig.Stored.Email);
        Assert.Equal(string.Empty, Meta(rig, AvatarManager.PendingEmailKey));
        Assert.True((await rig.Manager.ConfirmEmailChangeAsync(rig.AvatarId, token)).IsError); // single use
    }

    [Fact]
    public async Task AnExpiredEmailChangeCodeIsRefused()
    {
        var rig = new PasswordResetRig();
        await rig.Manager.RequestEmailChangeAsync(rig.AvatarId, PasswordResetRig.Password, "new@example.org");
        string token = System.Text.RegularExpressions.Regex.Match(rig.Mails[^1].Html, "<b>(.+?)</b>").Groups[1].Value;
        rig.Edit(a => a.MetaData[AvatarManager.PendingEmailExpiresKey] = DateTime.UtcNow.AddMinutes(-1).ToString("O"));

        Assert.True((await rig.Manager.ConfirmEmailChangeAsync(rig.AvatarId, token)).IsError);
        Assert.Equal(PasswordResetRig.Email, rig.Stored.Email);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task AnInvalidNewAddressIsRefused(string address)
    {
        var rig = new PasswordResetRig();
        Assert.True((await rig.Manager.RequestEmailChangeAsync(rig.AvatarId, PasswordResetRig.Password, address)).IsError);
    }

    [Fact]
    public async Task APasswordChangeNeedsARecentSignInAndTheCurrentPassword()
    {
        var rig = new PasswordResetRig();
        string before = rig.Stored.Password;

        var stale = await rig.Manager.ChangePasswordAsync(rig.AvatarId, PasswordResetRig.Password, "a-brand-new-password", DateTime.UtcNow.AddHours(-2));
        Assert.True(stale.IsError);
        Assert.Equal("RECENT_SIGN_IN_REQUIRED", stale.ErrorCode);
        var unknown = await rig.Manager.ChangePasswordAsync(rig.AvatarId, PasswordResetRig.Password, "a-brand-new-password", null);
        Assert.Equal("RECENT_SIGN_IN_REQUIRED", unknown.ErrorCode);
        var wrong = await rig.Manager.ChangePasswordAsync(rig.AvatarId, "wrong", "a-brand-new-password", DateTime.UtcNow);
        Assert.True(wrong.IsError);
        Assert.Equal(before, rig.Stored.Password);

        var changed = await rig.Manager.ChangePasswordAsync(rig.AvatarId, PasswordResetRig.Password, "a-brand-new-password", DateTime.UtcNow);
        Assert.False(changed.IsError, changed.Message);
        Assert.NotEqual(before, rig.Stored.Password);
    }

    [Fact]
    public async Task APasswordChangeRevokesEveryOtherRefreshToken()
    {
        var rig = new PasswordResetRig();
        rig.Edit(a => a.RefreshTokens = new List<NextGenSoftware.OASIS.API.Core.Objects.RefreshToken>
        {
            new() { Token = "current", Created = DateTime.UtcNow.AddHours(-1), Expires = DateTime.UtcNow.AddDays(1) },
            new() { Token = "other", Created = DateTime.UtcNow.AddHours(-1), Expires = DateTime.UtcNow.AddDays(1) }
        });

        var changed = await rig.Manager.ChangePasswordAsync(rig.AvatarId, PasswordResetRig.Password, "a-brand-new-password", DateTime.UtcNow, "current");
        Assert.False(changed.IsError, changed.Message);
        Assert.Null(rig.Stored.RefreshTokens.Single(t => t.Token == "current").Revoked);
        Assert.NotNull(rig.Stored.RefreshTokens.Single(t => t.Token == "other").Revoked);
    }
}
