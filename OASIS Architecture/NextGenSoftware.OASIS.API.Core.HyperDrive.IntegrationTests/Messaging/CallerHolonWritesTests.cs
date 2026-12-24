using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// Caller-facing holon saves and deletes check every holon in the graph they would write against the caller, on a
/// real legacy HolonManager over a real SQLite store (the same store the messaging tests use).
/// </summary>
public sealed partial class MessagingSqliteTests
{
    private async Task<Guid> StoreHolonAsync(Guid owner, string name, params Holon[] children)
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = name, Children = children.Cast<IHolon>().ToList() };
        var saved = await _legacy.SaveHolonAsync(holon, owner);
        Assert.False(saved.IsError, saved.Message);
        return holon.Id;
    }

    private async Task<string?> StoredNameAsync(Guid id)
    {
        var loaded = await _legacy.LoadHolonAsync(id);
        Assert.False(loaded.IsError, loaded.Message);
        return loaded.Result.Name;
    }

    [Fact]
    public async Task CallerSave_RefusesAChildThatIsAnotherAvatarsHolon_AndLeavesItUnchanged()
    {
        var victimChild = await StoreHolonAsync(_alice, "victim child");
        var graph = new Holon { Id = Guid.NewGuid(), Name = "mine" };
        graph.Children.Add(new Holon { Id = victimChild, Name = "overwritten" });

        var saved = await _legacy.SaveHolonForCallerAsync(graph, _carol, callerIsWizard: false);

        Assert.True(saved.IsError);
        Assert.Equal(CallerHolonWrites.ForbiddenCode, saved.ErrorCode);
        Assert.Equal("victim child", await StoredNameAsync(victimChild));
    }

    [Fact]
    public async Task CallerSave_RefusesAGrandchildThatIsAnotherAvatarsHolon()
    {
        var victim = await StoreHolonAsync(_alice, "victim grandchild");
        var middle = new Holon { Id = Guid.NewGuid(), Name = "middle" };
        middle.Children.Add(new Holon { Id = victim, Name = "overwritten" });
        var graph = new Holon { Id = Guid.NewGuid(), Name = "mine" };
        graph.Children.Add(middle);

        var saved = await _legacy.SaveHolonForCallerAsync(graph, _carol, false);

        Assert.Equal(CallerHolonWrites.ForbiddenCode, saved.ErrorCode);
        Assert.Equal("victim grandchild", await StoredNameAsync(victim));
    }

    [Theory]
    [InlineData(false, true, 0, true)]    // children are not saved at all: a foreign first-level child is not written
    [InlineData(true, true, 0, false)]    // children saved to any depth: a foreign first-level child is written
    [InlineData(true, false, 0, false)]   // not recursive: the first level of children is still written
    [InlineData(true, true, 1, false)]    // depth one: the first level is still written
    public async Task CallerSave_ChecksTheFirstLevelOnlyWhenChildrenAreSaved(bool saveChildren, bool recursive, int maxChildDepth, bool allowed)
    {
        var victim = await StoreHolonAsync(_alice, "victim child");
        var graph = new Holon { Id = Guid.NewGuid(), Name = "mine" };
        graph.Children.Add(new Holon { Id = victim, Name = "first level" });

        var decision = await CallerHolonWrites.ValidateAsync(_legacy, new[] { graph }, _carol, false, saveChildren, recursive, maxChildDepth);

        Assert.Equal(allowed, !decision.IsError);
    }

    [Theory]
    [InlineData(true, false, 0)]   // not recursive: grandchildren are not written
    [InlineData(true, true, 1)]    // depth one: grandchildren are not written
    public async Task CallerSave_DoesNotCheckGrandchildrenTheDepthRulesExclude(bool saveChildren, bool recursive, int maxChildDepth)
    {
        var victim = await StoreHolonAsync(_alice, "victim grandchild");
        var middle = new Holon { Id = Guid.NewGuid(), Name = "middle" };
        middle.Children.Add(new Holon { Id = victim, Name = "not part of this save" });
        var graph = new Holon { Id = Guid.NewGuid(), Name = "mine" };
        graph.Children.Add(middle);

        var decision = await CallerHolonWrites.ValidateAsync(_legacy, new[] { graph }, _carol, false, saveChildren, recursive, maxChildDepth);

        Assert.False(decision.IsError, decision.Message);
    }

    [Fact]
    public async Task CallerSave_RefusesAnotherAvatarsTopHolon()
    {
        var victim = await StoreHolonAsync(_alice, "victim");

        var saved = await _legacy.SaveHolonForCallerAsync(new Holon { Id = victim, Name = "overwritten" }, _carol, false);

        Assert.Equal(CallerHolonWrites.ForbiddenCode, saved.ErrorCode);
        Assert.Equal("victim", await StoredNameAsync(victim));
    }

    [Fact]
    public async Task CallerSave_UpdatesTheCallersOwnHolon()
    {
        var own = await StoreHolonAsync(_carol, "before");

        var saved = await _legacy.SaveHolonForCallerAsync(new Holon { Id = own, Name = "after" }, _carol, false);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("after", await StoredNameAsync(own));
    }

    [Fact]
    public async Task CallerBatchSave_RefusesAnotherAvatarsChild_AndNothingIsSaved()
    {
        var victim = await StoreHolonAsync(_alice, "victim");
        var fresh = new Holon { Id = Guid.NewGuid(), Name = "fresh" };
        var second = new Holon { Id = Guid.NewGuid(), Name = "second" };
        second.Children.Add(new Holon { Id = victim, Name = "overwritten" });

        var saved = await _legacy.SaveHolonsForCallerAsync(new IHolon[] { fresh, second }, _carol, false);

        Assert.Equal(CallerHolonWrites.ForbiddenCode, saved.ErrorCode);
        Assert.Equal("victim", await StoredNameAsync(victim));
        Assert.True((await _legacy.LoadHolonAsync(fresh.Id)).IsError);
    }

    [Fact]
    public async Task CallerBatchSave_RefusesWhenTheOwnershipLookupFails()
    {
        // A manager whose storage cannot be reached: every lookup fails, so the save must be refused.
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { RecordIdKey = "messaging-test-record-id-key" } } };
        var unreachable = new HolonManager(null, dna, new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false });

        var saved = await unreachable.SaveHolonsForCallerAsync(
            new IHolon[] { new Holon { Id = Guid.NewGuid(), Name = "x" } }, _carol, false);

        Assert.True(saved.IsError);
        Assert.Equal(CallerHolonWrites.LookupFailedCode, saved.ErrorCode);
    }

    [Fact]
    public async Task CallerSave_StoresANewHolonAsCreatedByTheCaller_WhateverTheBodySays()
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = "new", CreatedByAvatarId = _alice, IsNewHolon = false, Version = 3 };

        var saved = await _legacy.SaveHolonForCallerAsync(holon, _carol, false);

        Assert.False(saved.IsError, saved.Message);
        var stored = await _legacy.LoadHolonAsync(holon.Id);
        Assert.Equal(_carol, stored.Result.CreatedByAvatarId);
    }

    [Fact]
    public async Task CallerSave_LetsAWizardOverwriteAnotherAvatarsHolon()
    {
        var victim = await StoreHolonAsync(_alice, "victim");

        var saved = await _legacy.SaveHolonForCallerAsync(new Holon { Id = victim, Name = "by wizard" }, _carol, callerIsWizard: true);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("by wizard", await StoredNameAsync(victim));
    }

    [Fact]
    public async Task CallerDelete_RefusesAnotherAvatarsHolon_AndDeletesTheCallersOwn()
    {
        var victim = await StoreHolonAsync(_alice, "victim");
        var own = await StoreHolonAsync(_carol, "own");

        var refused = await _legacy.DeleteHolonForCallerAsync(victim, _carol, false, softDelete: false);
        Assert.Equal(CallerHolonWrites.ForbiddenCode, refused.ErrorCode);
        Assert.Equal("victim", await StoredNameAsync(victim));

        var deleted = await _legacy.DeleteHolonForCallerAsync(own, _carol, false, softDelete: false);
        Assert.False(deleted.IsError, deleted.Message);
        Assert.True((await _legacy.LoadHolonAsync(own)).IsError);
    }

    [Theory]
    [InlineData("null", CallerHolonWrites.LookupFailedCode)]
    [InlineData("error", CallerHolonWrites.LookupFailedCode)]
    [InlineData("warning", CallerHolonWrites.LookupFailedCode)]
    [InlineData("wrong-id", CallerHolonWrites.LookupFailedCode)]
    [InlineData("unconfirmed-absence", CallerHolonWrites.LookupFailedCode)]
    [InlineData("other-owner", CallerHolonWrites.ForbiddenCode)]
    [InlineData("empty-caller", CallerHolonWrites.ForbiddenCode)]
    [InlineData("unowned", CallerHolonWrites.ForbiddenCode)]
    [InlineData("owner", null)]
    [InlineData("absent", null)]
    [InlineData("explicit-absence", null)]
    public void LookupDecisionFailsClosedUnlessTheLookupEstablishesPermission(string scenario, string? code)
    {
        var id = Guid.NewGuid(); var caller = Guid.NewGuid(); var cause = new IOException("owned lookup failure");
        var existing = new Holon { Id = id, CreatedByAvatarId = caller };
        var lookup = new OASISResult<IHolon> { Result = existing, IsLoaded = true };
        if (scenario == "error") { lookup.IsError = true; lookup.Exception = cause; }
        if (scenario == "warning") { lookup.IsWarning = true; lookup.Exception = cause; }
        if (scenario == "wrong-id") existing.Id = Guid.NewGuid();
        if (scenario == "other-owner") existing.CreatedByAvatarId = Guid.NewGuid();
        if (scenario == "unowned") existing.CreatedByAvatarId = Guid.Empty;
        if (scenario == "absent") lookup.Result = null;
        if (scenario == "unconfirmed-absence") { lookup.Result = null; lookup.IsLoaded = false; }
        if (scenario == "explicit-absence")
            lookup = new OASISResult<IHolon> { ErrorCode = OASISResultErrorCodes.RecordNotFound };

        var result = CallerHolonWrites.ValidateLookup(scenario == "null" ? null! : lookup, id, scenario == "empty-caller" ? Guid.Empty : caller);

        Assert.Equal(code, result.ErrorCode);
        Assert.Equal(code != null, result.IsError);
        Assert.Equal(code == null, result.Result);
        if (scenario is "error" or "warning") Assert.Same(cause, result.Exception);
    }
}
