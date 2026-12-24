using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public partial class CosmicTrackingTests
{
    // Saving is not deleting: a collaborator with Write but not Delete must not soft-delete or undelete a shared holon
    // by saving it with the deletion fields set. The write the provider is asked to make keeps the stored values.
    [Theory]
    [InlineData(false)] // sets them on a live record: would soft-delete
    [InlineData(true)]  // clears them on a deleted record: would undelete
    public async Task AWriterWithoutDeleteCannotSoftDeleteOrUndeleteBySaving(bool storedIsDeleted)
    {
        var fixture = Fixture(true, conditional: true);
        var actor = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var deletedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var record = new Holon { Id = Guid.NewGuid(), CreatedByAvatarId = owner, Name = "shared" };
        if (storedIsDeleted) { record.DeletedDate = deletedAt; record.DeletedByAvatarId = owner; }
        record.MetaData[HolonPermissions.MetadataKey] = HolonPermissionSet.Empty
            .With(b => b.SetGrant(HolonPermissionSet.Key(actor), HolonPermission.Read | HolonPermission.Write)).Encode().Result;
        fixture.Provider.Setup(provider => provider.LoadHolonAsync(record.Id, false, true, 0, true, false, 0))
            .ReturnsAsync(new OASISResult<IHolon>(record) { IsLoaded = true });
        ConditionalHolonWriteRequest? submitted = null;
        fixture.Provider.As<IConditionalHolonStorageProvider>()
            .Setup(provider => provider.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ConditionalHolonWriteRequest, CancellationToken>((request, _) => submitted = request)
            .ReturnsAsync(new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = "COSMIC_CONCURRENCY_CONFLICT", Message = "capture only" });
        var edit = new Holon { Id = record.Id, CreatedByAvatarId = owner, Name = "shared" };
        edit.MetaData[HolonPermissions.MetadataKey] = record.MetaData[HolonPermissions.MetadataKey];
        if (!storedIsDeleted) { edit.DeletedDate = DateTime.UtcNow; edit.DeletedByAvatarId = actor; }
        var expected = new Dictionary<Guid, Guid?> { [record.Id] = Guid.NewGuid() };

        var result = await fixture.Manager.SaveOwnedHolonAsync(edit, actor, new CosmicWriteOptions(Guid.NewGuid(), expected));

        result.ErrorCode.Should().NotBe("COSMIC_WRITE_FORBIDDEN");
        submitted.Should().NotBeNull("the writer may save, just not delete");
        var staged = submitted!.Roots.Should().ContainSingle().Subject;
        staged.DeletedDate.Should().Be(storedIsDeleted ? deletedAt : DateTime.MinValue);
        staged.DeletedByAvatarId.Should().Be(storedIsDeleted ? owner : Guid.Empty);
    }

    [Fact]
    public async Task ANewHolonSavedWithDeletionFieldsStartsWithThemEmpty()
    {
        var fixture = Fixture(true, conditional: true);
        var actor = Guid.NewGuid();
        fixture.Provider.Setup(provider => provider.LoadHolonAsync(It.IsAny<Guid>(), false, true, 0, true, false, 0))
            .ReturnsAsync(new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound });
        ConditionalHolonWriteRequest? submitted = null;
        fixture.Provider.As<IConditionalHolonStorageProvider>()
            .Setup(provider => provider.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ConditionalHolonWriteRequest, CancellationToken>((request, _) => submitted = request)
            .ReturnsAsync(new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = "COSMIC_CONCURRENCY_CONFLICT", Message = "capture only" });
        var created = new Holon { Id = Guid.NewGuid(), Name = "new", DeletedDate = DateTime.UtcNow, DeletedByAvatarId = Guid.NewGuid() };

        await fixture.Manager.SaveOwnedHolonAsync(created, actor, new CosmicWriteOptions(Guid.NewGuid()));

        submitted.Should().NotBeNull();
        var staged = submitted!.Roots.Should().ContainSingle().Subject;
        staged.DeletedDate.Should().Be(DateTime.MinValue);
        staged.DeletedByAvatarId.Should().Be(Guid.Empty);
    }


    // A settings record planted by another avatar is replaced by the system's own write (not refused for lack of Write),
    // at the planted record's revision, with none of the planted content.
    [Fact]
    public async Task TheSystemTakesBackASettingsIdPlantedByAnotherAvatarUnderV2()
    {
        var fixture = Fixture(true, conditional: true);
        var avatar = Guid.NewGuid();
        var attacker = Guid.NewGuid();
        var id = NextGenSoftware.OASIS.API.Core.Helpers.KeyedRecordId.Derive(FixtureRecordIdKey,
            NextGenSoftware.OASIS.API.Core.Helpers.KeyedRecordId.SettingsPurpose, $"settings:{avatar:D}:karma");
        var planted = new Holon { Id = id, CreatedByAvatarId = attacker, Name = "planted" };
        planted.MetaData["totalKarma"] = 999L;
        planted.MetaData["planted"] = true;
        var revision = Guid.NewGuid();
        CosmicConcurrency.SetProviderRevisionId(planted, Core.Enums.ProviderType.SQLLiteDBOASIS, revision);
        // Every other id, the old unkeyed one included, holds nothing.
        fixture.Provider.Setup(provider => provider.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound });
        fixture.Provider.Setup(provider => provider.LoadHolonAsync(id, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(new OASISResult<IHolon>(planted) { IsLoaded = true });
        ConditionalHolonWriteRequest? submitted = null;
        fixture.Provider.As<IConditionalHolonStorageProvider>()
            .Setup(provider => provider.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<CancellationToken>()))
            .Callback<ConditionalHolonWriteRequest, CancellationToken>((request, _) => submitted = request)
            .ReturnsAsync(new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = "COSMIC_CONCURRENCY_CONFLICT", Message = "capture only" });
        IReadOnlyDictionary<string, object>? seen = null;

        var result = await fixture.Manager.SaveSettingsConditionallyAsync(avatar, "karma", current =>
        {
            seen = current;
            return new OASISResult<Dictionary<string, object>>(new Dictionary<string, object> { ["totalKarma"] = 5L });
        });

        result.ErrorCode.Should().Be("COSMIC_CONCURRENCY_CONFLICT", "the write reached the provider instead of being refused");
        seen.Should().NotBeNull();
        seen!.Should().NotContainKey("planted");
        submitted.Should().NotBeNull();
        var staged = submitted!.Roots.Should().ContainSingle().Subject;
        staged.MetaData.Should().NotContainKey("planted");
        staged.MetaData["totalKarma"].Should().Be(5L);
        staged.MetaData["oasisEntityType"].Should().Be("settings");
        staged.MetaData["settingsAvatarId"].Should().Be(avatar.ToString());
        submitted.Write.Conditions.Should().ContainSingle().Which.ExpectedRevisionId.Should().Be(revision);
    }
}
