using System;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Serialization;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class AvatarStorageRecordJsonTests
{
    // Providers write the record through methods that hold it as object, then read their row back as an avatar.
    [Fact]
    public void ARecordStoredAsAnObjectReadsBackAsAnAvatar()
    {
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "stored", Email = "stored@example.invalid", Password = "stored-password-hash" };

        string json = StoredRecordJson.Serialize<object>(AvatarStorageRecord.From(avatar));
        var read = StoredRecordJson.DeserializeStored<Avatar>(json);

        Assert.Equal(avatar.Id, read.Id);
        Assert.Equal("stored", read.Username);
        Assert.Null(read.Password);
        Assert.DoesNotContain("stored-password-hash", json);
    }
}
