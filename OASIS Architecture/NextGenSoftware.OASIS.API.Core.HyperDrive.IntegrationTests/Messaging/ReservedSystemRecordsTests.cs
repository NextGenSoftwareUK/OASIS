using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// Records the WEB6 managers find by entity type, metadata key or holon type are written only inside the system-record
/// scope. An ordinary save or delete, which is what the public data API performs for any signed-in avatar, cannot
/// create, change or remove one. Real legacy and V2 managers over the real SQLite store.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    [Theory]
    [InlineData("a2aAgentCard")]
    [InlineData("a2aAgentMessage")]
    [InlineData("a2aAgentTask")]
    [InlineData("a2aProtocolTask")]
    [InlineData("sandboxSubscription")]
    [InlineData("sandboxSubscriptionAudit")]
    [InlineData("sandboxSubscriptionUsage")]
    public async Task OrdinarySave_RefusesReservedEntityTypes(string entityType)
    {
        Assert.True((await _holons.SaveHolonAsync(Record(Guid.NewGuid(), ("oasisEntityType", entityType)), _carol)).IsError);
        Assert.True((await _legacy.SaveHolonAsync(Record(Guid.NewGuid(), ("oasisEntityType", entityType)), _carol)).IsError);
    }

    [Theory]
    [InlineData("Web6ChannelBindingKey")]
    [InlineData("Web6ChannelBindingAvatar")]
    [InlineData("Web6ChannelBinding")]
    [InlineData("Web6ChannelLinkCodeHash")]
    [InlineData("a2aRecordId")]
    [InlineData("a2aPayload")]
    [InlineData("a2aTo")]
    [InlineData("a2aDelegator")]
    [InlineData("a2aAssignee")]
    [InlineData("HerzId")]
    [InlineData("HerzVoucherId")]
    [InlineData("web6channelbindingkey")]
    [InlineData("HERZID")]
    public async Task OrdinarySave_RefusesEveryReservedMetaDataKey_WhateverItsCase(string key)
    {
        var legacy = await _legacy.SaveHolonAsync(Record(Guid.NewGuid(), (key, "x")), _carol);
        var v2 = await _holons.SaveHolonAsync(Record(Guid.NewGuid(), (key, "x")), _carol);

        Assert.True(legacy.IsError);
        Assert.Equal(SystemHolonWrites.DeniedErrorCode, legacy.ErrorCode);
        Assert.True(v2.IsError);
    }

    [Theory]
    [InlineData(HolonType.OrchestratorAdapter)]
    [InlineData(HolonType.ReasoningAgent)]
    public async Task OrdinarySave_RefusesTheReservedHolonTypes(HolonType type)
    {
        var holon = new Holon(type) { Id = Guid.NewGuid(), Name = "adapter" };

        Assert.True((await _legacy.SaveHolonAsync(holon, _carol)).IsError);
        Assert.True((await _holons.SaveHolonAsync(new Holon(type) { Id = Guid.NewGuid(), Name = "adapter" }, _carol)).IsError);
    }

    [Fact]
    public async Task OrdinarySave_RefusesAReservedRecordNestedAsAChild()
    {
        var parent = Record(Guid.NewGuid(), ("kind", "ordinary"));
        Assert.False(parent.AddHolon(Record(Guid.NewGuid(), ("a2aPayload", "{}")), _carol, saveHolon: false).IsError);

        Assert.True((await _legacy.SaveHolonAsync(parent, _carol)).IsError);
    }

    [Fact]
    public async Task SystemRecordSave_WritesAReservedRecord_AndALoadSeesIt()
    {
        var id = Guid.NewGuid();
        var saved = await _legacy.SaveSystemRecordAsync(Record(id, ("oasisEntityType", "a2aAgentCard"), ("a2aRecordId", "a2aAgentCard:x")), _alice);
        Assert.False(saved.IsError, saved.Message);

        var found = await _legacy.LoadHolonsByMetaDataAsync("a2aRecordId", "a2aAgentCard:x");
        Assert.Equal(id, Assert.Single(found.Result).Id);
    }

    [Fact]
    public async Task OrdinaryDelete_RefusesAReservedRecord_AndTheSystemDeleteRemovesIt()
    {
        var id = Guid.NewGuid();
        Assert.False((await _legacy.SaveSystemRecordAsync(Record(id, ("Web6ChannelBindingKey", "slack:u1")), _alice)).IsError);

        var soft = await _legacy.DeleteHolonAsync(id, _carol, true);
        var hard = await _legacy.DeleteHolonAsync(id, _carol, false);

        Assert.True(soft.IsError);
        Assert.True(hard.IsError);
        Assert.False((await _legacy.LoadHolonAsync(id)).IsError);

        var removed = await _legacy.DeleteSystemRecordAsync(id, _alice, false);
        Assert.False(removed.IsError, removed.Message);
        Assert.True((await _legacy.LoadHolonAsync(id)).IsError);
    }

    [Fact]
    public async Task SystemRetirement_RejectsAnOutdatedRevision_AndCommitsTheMatchingAuditAtomically()
    {
        const ProviderType provider = ProviderType.SQLLiteDBOASIS;
        var subscriptionId = Guid.NewGuid();
        var activationId = Guid.NewGuid();
        var retirementId = Guid.NewGuid();
        var subscription = Record(subscriptionId, ("oasisEntityType", "sandboxSubscription"), ("outstanding", 0));
        var activation = Record(activationId, ("oasisEntityType", "sandboxSubscriptionAudit"));
        var initial = await _holons.SaveConditionalSystemRecordsAsync(new[] { subscription, activation }, _alice,
            new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = null, [activationId] = null }), provider);
        Assert.False(initial.IsError, initial.Message);

        var read = await _holons.LoadHolonForWriteAsync(subscriptionId, _alice, provider);
        Assert.False(read.IsError, read.Message);
        var previous = read.Result.Record;
        var oldRevision = CosmicConcurrency.GetProviderRevisionId(previous, provider);
        Assert.NotNull(oldRevision);
        previous.MetaData["outstanding"] = 1;
        var update = await _holons.SaveConditionalSystemRecordsAsync(new[] { previous }, _alice,
            new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = oldRevision }), provider);
        Assert.False(update.IsError, update.Message);

        var retirement = Record(retirementId, ("oasisEntityType", "sandboxSubscriptionAudit"));
        var stale = await _holons.RetireConditionalSystemRecordAsync(previous, retirement, _alice,
            new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = oldRevision, [retirementId] = null }), provider);
        Assert.True(stale.IsError);
        Assert.True((await _holons.LoadHolonForWriteAsync(retirementId, _alice, provider)).IsError);

        var latest = await _holons.LoadHolonForWriteAsync(subscriptionId, _alice, provider);
        Assert.False(latest.IsError, latest.Message);
        var revision = CosmicConcurrency.GetProviderRevisionId(latest.Result.Record, provider);
        Assert.NotNull(revision);
        Assert.NotEqual(oldRevision, revision);
        var retired = await _holons.RetireConditionalSystemRecordAsync(latest.Result.Record, retirement, _alice,
            new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = revision, [retirementId] = null }), provider);
        Assert.False(retired.IsError, retired.Message);
        Assert.True((await _holons.LoadHolonForWriteAsync(subscriptionId, _alice, provider)).IsError);
        Assert.False((await _holons.LoadHolonForWriteAsync(activationId, _alice, provider)).IsError);
        Assert.False((await _holons.LoadHolonForWriteAsync(retirementId, _alice, provider)).IsError);
    }

    [Fact]
    public async Task OrdinaryDelete_StillDeletesAnOrdinaryHolon()
    {
        var id = await StoreHolonAsync(_alice, "ordinary");

        var deleted = await _legacy.DeleteHolonAsync(id, _alice, false);

        Assert.False(deleted.IsError, deleted.Message);
    }

    [Fact]
    public void ExactlyOneLookup_RefusesDuplicates_IgnoresStrangers_AndReturnsNullWhenAbsent()
    {
        var system = Guid.NewGuid();
        IHolon Made(Guid creator) => new Holon { Id = Guid.NewGuid(), CreatedByAvatarId = creator };
        var mine = Made(_alice);
        var stranger = Made(_carol);

        bool Expected(IHolon h) => SystemRecordLookup.IsCreatedBySystemOrAvatar(h, _alice, system);

        Assert.Same(mine, SystemRecordLookup.SelectExactlyOne(new[] { mine, stranger }, Expected, "card").Result);
        Assert.Null(SystemRecordLookup.SelectExactlyOne(new[] { stranger }, Expected, "card").Result);
        Assert.False(SystemRecordLookup.SelectExactlyOne(new[] { stranger }, Expected, "card").IsError);
        Assert.Null(SystemRecordLookup.SelectExactlyOne(Array.Empty<IHolon>(), Expected, "card").Result);

        var duplicate = SystemRecordLookup.SelectExactlyOne(new[] { mine, Made(system) }, Expected, "card");
        Assert.True(duplicate.IsError);
        Assert.Equal(SystemRecordLookup.AmbiguousErrorCode, duplicate.ErrorCode);
        var systemOnly = Made(system);
        Assert.Same(systemOnly, SystemRecordLookup.SelectExactlyOne(new[] { systemOnly }, Expected, "card").Result);
    }
}
