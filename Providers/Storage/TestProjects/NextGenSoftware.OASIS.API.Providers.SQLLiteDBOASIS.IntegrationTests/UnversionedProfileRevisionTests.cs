using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces.Providers;
using Xunit;
using FluentAssertions;
namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;
public partial class SQLLiteDBOASISIntegrationTests
{
    // Real embedded SQLite: a row saved before revisions existed edits through the unversioned
    // marker once, becomes Version 1 with no previous version, and a second identical edit conflicts.
    [Fact]
    public async Task UnversionedAccountEditsOnceThenConflicts()
    {
        using var provider=new SQLLiteDBOASIS(TestConnectionString);
        (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();
        var username="legacy-"+Guid.NewGuid().ToString("N");
        var avatar=new Avatar{Username=username,Email=username+"@example.invalid",IsActive=true,
            AvatarType=new NextGenSoftware.Utilities.EnumValue<Core.Enums.AvatarType>(Core.Enums.AvatarType.User)};
        (await provider.SaveAvatarAsync(avatar)).IsError.Should().BeFalse();
        var detail=new AvatarDetail{Id=avatar.Id,Username=username,Email=username+"@example.invalid",IsActive=true};
        (await provider.SaveAvatarDetailAsync(detail)).IsError.Should().BeFalse();
        using(var raw=new SqliteConnection(TestConnectionString))
        {
            raw.Open();
            foreach(var table in new[]{"Avatar","AvatarDetail"})
            {
                using var command=raw.CreateCommand();
                command.CommandText="UPDATE "+table+" SET Version=0,VersionId=$empty,PreviousVersionId=$empty WHERE Username=$u";
                command.Parameters.AddWithValue("$empty",Guid.Empty);command.Parameters.AddWithValue("$u",username);
                command.ExecuteNonQuery().Should().BeGreaterThan(0);
            }
        }
        var edit=()=>new AvatarProfileMutation(avatar.Id,AvatarProfileRevision.Unversioned,AvatarProfileRevision.Unversioned,
            new[]{new KeyValuePair<AvatarProfileProperty,string>(AvatarProfileProperty.FirstName,"Edited")});
        var first=edit();
        var saved=await provider.ApplyAvatarProfileAsync(avatar.Id,first);
        saved.IsError.Should().BeFalse(saved.Message);
        saved.Result.AvatarRevision.Version.Should().Be(1);
        saved.Result.AvatarRevision.VersionId.Should().Be(first.AvatarNextVersionId);
        using(var raw=new SqliteConnection(TestConnectionString))
        {
            raw.Open();using var command=raw.CreateCommand();
            command.CommandText="SELECT Version,PreviousVersionId FROM Avatar WHERE Username=$u";command.Parameters.AddWithValue("$u",username);
            using var reader=command.ExecuteReader();reader.Read().Should().BeTrue();
            reader.GetInt32(0).Should().Be(1);reader.GetGuid(1).Should().Be(Guid.Empty);
        }
        var second=await provider.ApplyAvatarProfileAsync(avatar.Id,edit());
        second.IsError.Should().BeTrue();second.ErrorCode.Should().Be(AvatarProfileErrors.Conflict);
    }
}
