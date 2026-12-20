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
    [InlineData("foundersPendingActivation")]
    public async Task OrdinarySave_RefusesEveryA2aEntityType(string entityType)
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
    public async Task PendingFounderActivation_UsesOneRevisionAndRejectsOrdinaryOverwrite()
    {
        const ProviderType authority = ProviderType.SQLLiteDBOASIS;
        var id = Guid.NewGuid();
        var pending = Record(id, ("oasisEntityType", "foundersPendingActivation"), ("state", "issued"));
        var created = await _holons.UpdateSystemRecordAsync(pending, _alice, Guid.NewGuid(), null, authority);
        Assert.False(created.IsError, created.Message);
        Assert.True(created.IsSaved);

        var current = await _holons.LoadHolonForWriteAsync(id, _alice, authority);
        Assert.False(current.IsError, current.Message);
        var revision = CosmicConcurrency.GetProviderRevisionId(current.Result.Record, authority);
        Assert.NotNull(revision);

        var first = current.Result.Record;
        first.MetaData["state"] = "resent";
        var updated = await _holons.UpdateSystemRecordAsync(first, _alice, Guid.NewGuid(), revision, authority);
        Assert.False(updated.IsError, updated.Message);
        Assert.True(updated.IsSaved);

        var stale = Record(id, ("oasisEntityType", "foundersPendingActivation"), ("state", "expired"));
        Assert.True((await _holons.UpdateSystemRecordAsync(stale, _alice, Guid.NewGuid(), revision, authority)).IsError);
        var replacement = Record(id, ("state", "forged"));
        Assert.True((await _holons.SaveOwnedHolonAsync(replacement, _alice,
            new CosmicWriteOptions(Guid.NewGuid()), saveChildren: false, providerType: authority)).IsError);
        var persisted = await _holons.LoadHolonForWriteAsync(id, _alice, authority);
        Assert.False(persisted.IsError, persisted.Message);
        Assert.Equal("resent", persisted.Result.Record.MetaData["state"].ToString());
    }

    [Fact]
    public async Task PendingFounderActivation_ReissuesExpiredLinkAndClaimsOnlyOnce()
    {
        var now = DateTimeOffset.UtcNow;
        var manager = new FoundersActivationManager(_holons, ProviderType.SQLLiteDBOASIS, () => now);
        var email = $"{Guid.NewGuid():N}@example.invalid";
        var order = Guid.NewGuid().ToString("N");
        var created = await manager.RegisterAsync(_alice, email, order, _bob, "founder-test");
        Assert.False(created.IsError, created.Message);
        Assert.True(created.IsSaved);
        Assert.True((await manager.ReadAsync(_carol, email)).IsError);
        Assert.True((await manager.IssueAsync(_alice, email, order)).IsError);

        var first = await manager.IssueAsync(_alice, email, order, confirmMinted: true);
        Assert.False(first.IsError, first.Message);
        var read = await manager.ReadAsync(_alice, email);
        Assert.False(read.IsError, read.Message);
        Assert.Equal("issued", read.Result.State);
        Assert.Equal(now.AddDays(30), read.Result.ExpiresAt);

        now = now.AddDays(31);
        Assert.True((await manager.ClaimAsync(_alice, email, first.Result, Guid.NewGuid())).IsError);
        var second = await manager.IssueAsync(_alice, email, order);
        Assert.False(second.IsError, second.Message);
        Assert.NotEqual(first.Result, second.Result);
        Assert.True((await manager.ClaimAsync(_alice, email, first.Result, Guid.NewGuid())).IsError);

        var firstClaim = Guid.NewGuid();
        var secondClaim = Guid.NewGuid();
        var claims = await Task.WhenAll(manager.ClaimAsync(_alice, email, second.Result, firstClaim),
            manager.ClaimAsync(_alice, email, second.Result, secondClaim));
        Assert.Single(claims.Where(result => !result.IsError));
        var winner = claims[0].IsError ? secondClaim : firstClaim;
        var loser = winner == firstClaim ? secondClaim : firstClaim;
        Assert.True((await manager.FinishAsync(_alice, email, loser, true)).IsError);
        Assert.False((await manager.FinishAsync(_alice, email, winner, true)).IsError);
        Assert.True((await manager.IssueAsync(_alice, email, order)).IsError);
        Assert.True((await manager.ClaimAsync(_alice, email, second.Result, Guid.NewGuid())).IsError);
        Assert.Equal("consumed", (await manager.ReadAsync(_alice, email)).Result.State);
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
