using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// A change to an account is made on a fresh copy and declares the revision it was made from, so a store that compares revisions
/// refuses it when another request saved first; the update then loads again and re-applies the change.
/// </summary>
[Xunit.Collection("EmailManager")] // EmailManager is static: these must not run in parallel
public sealed class AvatarUpdateTests
{
    private static void AnotherRequestSaves(PasswordResetRig rig, string description)
        => rig.SaveFromAnotherRequest(stored =>
        {
            stored.Description = description;
            stored.PreviousVersionId = stored.VersionId;
            stored.VersionId = Guid.NewGuid();
            stored.Version++;
        });

    [Fact]
    public async Task AChangeToAnAccountDoesNotUndoANewerChangeToAnotherField()
    {
        var rig = new PasswordResetRig();
        int calls = 0;

        var result = await rig.Manager.UpdateAvatarAsync(rig.AvatarId, avatar =>
        {
            // The first copy is already old when the change is applied: another request saves the account first.
            if (calls++ == 0) AnotherRequestSaves(rig, "newer description");
            avatar.FirstName = "Changed";
            return null;
        });

        Assert.False(result.IsError, result.Message);
        Assert.Equal(2, calls);
        Assert.Equal(1, rig.RefusedSaves);
        Assert.Equal("Changed", rig.Stored.FirstName);
        Assert.Equal("newer description", rig.Stored.Description);
    }

    [Fact]
    public async Task AnUpdateThatKeepsLosingTheRaceReportsAConflictAndWritesNothing()
    {
        var rig = new PasswordResetRig();
        int calls = 0;
        string before = rig.Stored.FirstName ?? string.Empty;

        var result = await rig.Manager.UpdateAvatarAsync(rig.AvatarId, avatar =>
        {
            AnotherRequestSaves(rig, "race " + calls++);
            avatar.FirstName = "Never stored";
            return null;
        }, attempts: 3);

        Assert.True(result.IsError);
        Assert.Equal(OASISResultErrorCodes.AvatarSaveConflict, result.ErrorCode);
        Assert.Equal(OASISResultErrorCodes.AvatarSaveConflictMessage, result.Message);
        Assert.Equal(3, calls);
        Assert.Equal(3, rig.RefusedSaves);
        Assert.Equal(before, rig.Stored.FirstName ?? string.Empty);
    }

    [Fact]
    public async Task AChangeThatIsRefusedSavesNothing()
    {
        var rig = new PasswordResetRig();
        int saves = rig.StoredSaves;

        var result = await rig.Manager.UpdateAvatarAsync(rig.AvatarId, _ => "Not allowed.");

        Assert.True(result.IsError);
        Assert.Equal("Not allowed.", result.Message);
        Assert.Equal(saves, rig.StoredSaves);
    }

    [Fact]
    public async Task ProfileFieldsChangeOnlyTheNamedFields()
    {
        var rig = new PasswordResetRig();
        string passwordBefore = rig.Stored.Password;

        var result = await rig.Manager.UpdateAvatarProfileFieldsAsync(rig.AvatarId, new Dictionary<string, object>
            { ["firstName"] = "Ada", ["Title"] = "Dr" });

        Assert.False(result.IsError, result.Message);
        Assert.Equal("Ada", rig.Stored.FirstName);
        Assert.Equal("Dr", rig.Stored.Title);
        Assert.Equal(passwordBefore, rig.Stored.Password);
        Assert.Null(result.Result.Password);
    }

    [Theory, InlineData("password"), InlineData("Email"), InlineData("MetaData"), InlineData("refreshTokens"), InlineData("AvatarType")]
    public async Task AFieldThatIsNotAProfileFieldIsRefused(string name)
    {
        var rig = new PasswordResetRig();
        int saves = rig.StoredSaves;

        var result = await rig.Manager.UpdateAvatarProfileFieldsAsync(rig.AvatarId, new Dictionary<string, object> { [name] = "x" });

        Assert.True(result.IsError);
        Assert.Equal(saves, rig.StoredSaves);
    }

    [Fact]
    public async Task OnlyAWizardChangesAnAvatarType()
    {
        var rig = new PasswordResetRig();
        int saves = rig.StoredSaves;

        var refused = await rig.Manager.SetAvatarTypeAsync(rig.AvatarId, rig.AvatarId, AvatarType.Wizard);

        Assert.True(refused.IsError);
        Assert.Equal("AVATAR_NOT_WIZARD", refused.ErrorCode);
        Assert.Equal(saves, rig.StoredSaves);
        Assert.NotEqual(AvatarType.Wizard, rig.Stored.AvatarType.Value);

        rig.SaveFromAnotherRequest(stored => { stored.AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard); stored.PreviousVersionId = stored.VersionId; stored.VersionId = Guid.NewGuid(); stored.Version++; });
        var allowed = await rig.Manager.SetAvatarTypeAsync(rig.AvatarId, rig.AvatarId, AvatarType.User);

        Assert.False(allowed.IsError, allowed.Message);
        Assert.Equal(AvatarType.User, rig.Stored.AvatarType.Value);
    }

    [Fact]
    public async Task BeamingOutWritesOnlyTheBeamOutTimeSoAHeldCopyCannotUndoANewerChange()
    {
        var rig = new PasswordResetRig();
        IAvatar held = rig.Stored;                   // the copy held since login
        AnotherRequestSaves(rig, "changed while signed in");

        var result = await rig.Manager.BeamOutAsync(held);

        Assert.False(result.IsError, result.Message);
        Assert.Equal("changed while signed in", rig.Stored.Description);
        Assert.NotEqual(DateTime.MinValue, rig.Stored.LastBeamedOut);
    }

    [Fact]
    public async Task AMissingAccountIsReportedNotSaved()
    {
        var rig = new PasswordResetRig();
        int saves = rig.StoredSaves;

        var result = await rig.Manager.UpdateAvatarAsync(Guid.NewGuid(), _ => null);

        Assert.True(result.IsError);
        Assert.Equal(saves, rig.StoredSaves);
    }
}
