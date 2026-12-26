using FluentAssertions;
using RuntimeRecord = NextGenSoftware.OASIS.API.ONODE.Core.Holons.Runtime;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.STAR.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

[CollectionDefinition("ProviderManagerSingleton", DisableParallelization = true)]
public sealed class ProviderManagerSingletonCollection { }

/// <summary>
/// STARNET update and delete may only touch an existing record of the manager's own STARNET type that the caller owns.
/// Runs the real STARHolonManager and HolonManager against a throwaway in-memory storage provider.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class STARNETManagerOwnershipTests
{
    private static readonly Guid AvatarA = Guid.NewGuid();
    private static readonly Guid AvatarB = Guid.NewGuid();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EmptyRuntimeCollectionRecoversOnlyThePublishedActiveRelease(bool useAsync)
    {
        using var world = new World();
        var manager = world.RuntimeWithEmptyTypeCollection();
        var published = world.SeedRuntime(true, true);
        world.SeedRuntime(true, false);
        world.SeedRuntime(false, true);
        var result = useAsync ? await manager.LoadAllAsync(Guid.Empty, null) : manager.LoadAll(Guid.Empty, null);
        result.IsError.Should().BeFalse();
        result.Result.Select(item => item.Id).Should().Equal(published.Id);
    }

    [Theory]
    [InlineData("1.10.0", "1.9.12", false, true)]
    [InlineData("1.9.12", "1.10.0", false, false)]
    [InlineData("2.0.0", "1.2000000000.1", false, true)]
    [InlineData("1.2.3", "1.2.3", false, false)]
    [InlineData("1.2.3", "1.2.3", true, true)]
    [InlineData("1.2.4", "1.2.3", true, false)]
    public void ReleaseNumbersCompareEachComponent(string requested, string stored, bool edit, bool valid)
    {
        using var world = new World();
        var result = world.ManagerFor(AvatarA).ValidateVersion(requested, stored, "source", false, edit);
        result.IsError.Should().Be(!valid);
        result.Result.Should().Be(valid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LaterReleaseResolvesItsOwnDetailAndTheOriginalSeries(bool useAsync)
    {
        using var world = new World();
        var first = world.SeedRelease(AvatarA, "1.9.12", 1);
        var next = world.SeedRelease(AvatarA, "1.10.0", 2, first.Id);
        var manager = world.ManagerFor(AvatarA);
        var latest = useAsync ? await manager.LoadAsync(AvatarA, first.Id) : manager.Load(AvatarA, first.Id);
        latest.Result.Id.Should().Be(next.Id);
        var detail = useAsync ? await manager.LoadAsync(AvatarA, next.Id) : manager.Load(AvatarA, next.Id);
        detail.Result.Id.Should().Be(next.Id);
        var history = useAsync ? await manager.LoadVersionsAsync(AvatarA, next.Id) : manager.LoadVersions(next.Id);
        history.Result.Select(h => h.Id).Should().BeEquivalentTo(new[] { first.Id, next.Id });
        var draft = world.SeedRelease(AvatarA, "2.0.0", 3, first.Id, published: false);
        var visible = useAsync ? await manager.LoadAsync(Guid.Empty, first.Id) : manager.Load(Guid.Empty, first.Id);
        visible.Result.Id.Should().Be(next.Id);
        var hidden = useAsync ? await manager.LoadAsync(Guid.Empty, draft.Id) : manager.Load(Guid.Empty, draft.Id);
        hidden.Result.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnpublishingANewerReleaseLeavesTheEarlierReleasePublic(bool useAsync)
    {
        using var world = new World();
        var first = world.SeedRelease(AvatarA, "1.9.12", 1);
        var next = world.SeedRelease(AvatarA, "1.10.0", 2, first.Id);
        var manager = world.ManagerFor(AvatarA);
        var result = useAsync ? await manager.UnpublishAsync(AvatarA, next.Id, 0) :
            manager.Unpublish(AvatarA, next.Id, 0);
        result.IsError.Should().BeFalse(result.Message);
        result.Result.Id.Should().Be(next.Id);
        var own = await manager.LoadAsync(AvatarA, next.Id);
        own.Result.STARNETDNA.PublishedOnSTARNET.Should().BeFalse();
        var visible = await manager.LoadVersionsAsync(Guid.Empty, first.Id);
        visible.Result.Select(h => h.Id).Should().Equal(first.Id);
    }

    // ---- update ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task OtherAvatarCannotOverwriteAnOrdinaryHolonThroughUpdate()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var attack = new STARHolon { Id = victim.Id, Name = "overwritten by B", CreatedByAvatarId = AvatarB };
        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public void OtherAvatarCannotOverwriteAnOrdinaryHolonThroughSynchronousUpdate()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var attack = new STARHolon { Id = victim.Id, Name = "overwritten by B", CreatedByAvatarId = AvatarB };
        var result = world.ManagerFor(AvatarB).Update(AvatarB, attack);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task UpdateRefusesAStarnetRecordOfADifferentType()
    {
        using var world = new World();
        var plugin = world.SeedPlugin(AvatarA, "A plugin");
        var before = world.Snapshot(plugin.Id);

        var attack = new STARHolon { Id = plugin.Id, Name = "now a holon", CreatedByAvatarId = AvatarA };
        var result = await world.ManagerFor(AvatarA).UpdateAsync(AvatarA, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        world.Snapshot(plugin.Id).Should().Be(before);
    }

    [Fact]
    public async Task UpdateNeverCreatesARecordForAnUnknownId()
    {
        using var world = new World();
        var attack = new STARHolon { Id = Guid.NewGuid(), Name = "brand new", CreatedByAvatarId = AvatarB };

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        world.Contains(attack.Id).Should().BeFalse();
    }

    [Fact]
    public async Task OtherAvatarCannotUpdateAStarnetRecordOwnedBySomeoneElse()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon", published: true);
        var before = world.Snapshot(record.Id);

        var attack = new STARHolon { Id = record.Id, Name = "overwritten by B", CreatedByAvatarId = AvatarB };
        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(STARHolonManager.PermissionDeniedErrorCode);
        world.Snapshot(record.Id).Should().Be(before);
    }

    [Fact]
    public async Task OwnerCanStillUpdateTheirOwnRecord()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "Original name");

        var edit = new STARHolon { Id = record.Id, Name = "Renamed by A", Description = "edited", CreatedByAvatarId = AvatarA };
        var result = await world.ManagerFor(AvatarA).UpdateAsync(AvatarA, edit);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).Name.Should().Be("Renamed by A");
    }

    [Fact]
    public void CloneHasItsOwnDraftManifestWithoutTheOriginalReleaseOrUsage()
    {
        var source = new STARNETDNA
        {
            Id = Guid.NewGuid(), Name = "Released", CreatedByAvatarId = AvatarA,
            CreatedByAvatarUsername = "original", PublishedByAvatarId = AvatarA,
            PublishedOnSTARNET = true, PublishedToCloud = true, PublishedToPinata = true,
            PublishedProviderType = "IPFSOASIS", PinataIPFSHash = "source", FileSize = 123,
            Downloads = 4, TotalDownloads = 12, Installs = 2, TotalInstalls = 8
        };
        var copy = new STARHolon { Id = Guid.NewGuid(), Name = "Draft", Description = "New copy" };
        var dna = STARHolonManager.CloneDNAForNewHolon(source, copy, AvatarB);
        dna.Id.Should().Be(copy.Id);
        dna.Name.Should().Be(copy.Name);
        dna.Description.Should().Be(copy.Description);
        dna.CreatedByAvatarId.Should().Be(AvatarB);
        dna.CreatedByAvatarUsername.Should().BeNullOrEmpty();
        dna.PublishedByAvatarId.Should().Be(Guid.Empty);
        dna.PublishedOnSTARNET.Should().BeFalse();
        dna.PublishedToCloud.Should().BeFalse();
        dna.PublishedToPinata.Should().BeFalse();
        dna.PinataIPFSHash.Should().BeNullOrEmpty();
        dna.PublishedProviderType.Should().Be("None");
        dna.FileSize.Should().Be(0);
        dna.Downloads.Should().Be(0);
        dna.Installs.Should().Be(0);
        dna.TotalDownloads.Should().Be(0);
        dna.TotalInstalls.Should().Be(0);
        source.TotalDownloads.Should().Be(12);
        source.PublishedToCloud.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EditingAnOwnedRecordUpdatesItsStoredPackageManifest(bool useAsync)
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "Original title");
        var manager = world.ManagerFor(AvatarA);
        var read = await manager.LoadAsync(AvatarA, record.Id);
        read.IsError.Should().BeFalse(read.Message);
        var edit = read.Result;
        edit.Name = "Edited title";
        edit.Description = "Edited description";
        var saved = useAsync ? await manager.UpdateAsync(AvatarA, edit) : manager.Update(AvatarA, edit);
        saved.IsError.Should().BeFalse(saved.Message);

        var stored = world.Load(record.Id);
        var manifest = JsonConvert.DeserializeObject<STARNETDNA>(stored.MetaData["STARHolonDNAJSON"].ToString()!);
        manifest!.Id.Should().Be(record.Id);
        manifest.Name.Should().Be("Edited title");
        manifest.Description.Should().Be("Edited description");
        manifest.CreatedByAvatarId.Should().Be(AvatarA);
        manifest.PublishedOnSTARNET.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task DeactivateOnlyUpdatesTheStoredActivityOfTheOwnedRecord(bool useAsync, bool useDna)
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "Persisted title", published: true);
        record.Version.Should().Be(0);
        var detached = new STARHolon { Id = record.Id, Name = "Detached title", CreatedByAvatarId = AvatarB };
        var dna = new STARNETDNA { Id = record.Id, VersionSequence = 1, CreatedByAvatarId = AvatarB };
        var attacker = world.ManagerFor(AvatarB);
        var denied = useDna
            ? (useAsync ? await attacker.DeactivateAsync(AvatarB, dna) : attacker.Deactivate(AvatarB, dna))
            : (useAsync ? await attacker.DeactivateAsync(AvatarB, detached) : attacker.Deactivate(AvatarB, detached));
        denied.ErrorCode.Should().Be(STARHolonManager.PermissionDeniedErrorCode);
        world.Load(record.Id).MetaData.Should().NotContainKey("Active");

        var manager = world.ManagerFor(AvatarA);
        var saved = useDna
            ? (useAsync ? await manager.DeactivateAsync(AvatarA, dna) : manager.Deactivate(AvatarA, dna))
            : (useAsync ? await manager.DeactivateAsync(AvatarA, detached) : manager.Deactivate(AvatarA, detached));
        var stored = world.Load(record.Id);
        stored.IsActive.Should().BeFalse(saved.Message);
        saved.IsError.Should().BeFalse(saved.Message);
        stored.MetaData["Active"].Should().Be("0");
        stored.Name.Should().Be("Persisted title");
        stored.CreatedByAvatarId.Should().Be(AvatarA);
        detached.MetaData.Should().NotContainKey("Active");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OwnerCatalogueIncludesInactiveCreationsAndExcludesOtherOwners(bool useAsync)
    {
        using var world = new World();
        var active = world.SeedStarHolon(AvatarA, "Active creation", active: true);
        var inactive = world.SeedStarHolon(AvatarA, "Inactive creation", published: true, active: false);
        world.SeedStarHolon(AvatarB, "Other owner", published: true, active: true);
        world.SeedStarHolon(AvatarB, "Other owner with mismatched search metadata", published: true, active: true, metadataCreator: AvatarA);
        world.SeedStarHolon(AvatarA, "Deleted creation", active: false, deleted: true);

        var manager = world.ManagerFor(AvatarA);
        var records = useAsync ? await manager.LoadAllForAvatarAsync(AvatarA) : manager.LoadAllForAvatar(AvatarA);

        records.IsError.Should().BeFalse(records.Message);
        records.Result.Select(record => record.Id).Should().BeEquivalentTo(new[] { active.Id, inactive.Id });
        records.Result.Single(record => record.Id == inactive.Id).IsActive.Should().BeFalse();

        var activeRecords = await manager.LoadActiveForAvatarAsync(AvatarA);
        activeRecords.IsError.Should().BeFalse(activeRecords.Message);
        activeRecords.Result.Select(record => record.Id).Should().BeEquivalentTo(new[] { active.Id });
    }

    [Theory]
    [InlineData("Runtimes", DependencyType.Runtime)]
    [InlineData("Libraries", DependencyType.Library)]
    [InlineData("Templates", DependencyType.Template)]
    [InlineData("OAPPs", DependencyType.OAPP)]
    [InlineData("Zomes", DependencyType.Zome)]
    [InlineData("Holons", DependencyType.Holon)]
    [InlineData("NFTs", DependencyType.NFT)]
    [InlineData("GeoNFTs", DependencyType.GeoNFT)]
    [InlineData("Quests", DependencyType.Quest)]
    [InlineData("InventoryItems", DependencyType.InventoryItem)]
    public async Task DependencyReferenceRoundTripsTheExactIdentity(string listName, DependencyType dependencyType)
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "Owned dependent holon");
        var referenceId = Guid.NewGuid();
        var manager = world.ManagerFor(AvatarA);
        const string name = "Published dependency";
        const string version = "1.2.3";

        var added = await manager.SetDependencyReferenceAsync(AvatarA, record.Id, listName, referenceId, name, version, false);
        added.IsError.Should().BeFalse(added.Message);
        var stored = world.Load(record.Id);
        stored.MetaData.Should().ContainKey("STARHolonDNAJSON");
        stored.MetaData.Should().NotContainKey("HolonDNAJSON");
        var read = await manager.LoadAsync(AvatarA, record.Id);
        read.IsError.Should().BeFalse(read.Message);
        var list = (IEnumerable<STARNETDependency>)read.Result.STARNETDNA.Dependencies.GetType().GetProperty(listName)!.GetValue(read.Result.STARNETDNA.Dependencies)!;
        list.Should().ContainSingle();
        var dependency = list.Single();
        dependency.STARNETHolonId.Should().Be(referenceId);
        dependency.HolonId.Should().Be(referenceId);
        dependency.Type.Should().Be(dependencyType);
        dependency.Name.Should().Be(name);
        dependency.Version.Should().Be(version);

        var removed = await manager.SetDependencyReferenceAsync(AvatarA, record.Id, listName, referenceId, name, version, true);
        removed.IsError.Should().BeFalse(removed.Message);
        var after = await manager.LoadAsync(AvatarA, record.Id);
        after.IsError.Should().BeFalse(after.Message);
        var remaining = (IEnumerable<STARNETDependency>)after.Result.STARNETDNA.Dependencies.GetType().GetProperty(listName)!.GetValue(after.Result.STARNETDNA.Dependencies)!;
        remaining.Should().BeEmpty();
    }

    // ---- delete ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task DeleteDoesNotRemoveAHolonNamedByAnInstalledRecordThatAnotherAvatarPlanted()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var attackersOwn = world.SeedStarHolon(AvatarB, "B holon");
        world.SeedInstalledRecord(AvatarB, attackersOwn.Id, downloadedHolonId: victim.Id);
        var before = world.Snapshot(victim.Id);

        var result = await world.ManagerFor(AvatarB).DeleteAsync(AvatarB, attackersOwn.Id, 0);

        world.Snapshot(victim.Id).Should().Be(before);
        world.Load(victim.Id).DeletedByAvatarId.Should().Be(Guid.Empty);
        result.InnerMessages.Concat(new[] { result.Message ?? string.Empty }).Should().Contain(m => m.Contains(victim.Id.ToString()));
    }

    [Fact]
    public async Task DeleteIgnoresAnotherAvatarsInstalledRecordForTheSameItem()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarA, "A holon");
        var othersDownload = world.SeedDownloadedRecord(AvatarB);
        world.SeedInstalledRecord(AvatarB, mine.Id, othersDownload.Id);

        var result = await world.ManagerFor(AvatarA).DeleteAsync(AvatarA, mine.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(othersDownload.Id).DeletedByAvatarId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task DeleteRefusesAStarnetRecordOwnedBySomeoneElse()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon", published: true);
        var before = world.Snapshot(record.Id);

        var result = await world.ManagerFor(AvatarB).DeleteAsync(AvatarB, record.Id, 0);

        result.IsError.Should().BeTrue();
        world.Snapshot(record.Id).Should().Be(before);
    }

    [Fact]
    public async Task DeleteWithASuppliedHolonObjectUsesTheStoredRecordNotTheClaimedOwner()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var forged = new STARHolon { Id = victim.Id, Name = "forged", CreatedByAvatarId = AvatarB };
        forged.STARNETDNA = new STARNETDNA { Id = victim.Id, CreatedByAvatarId = AvatarB };
        var result = await world.ManagerFor(AvatarB).DeleteAsync(AvatarB, forged, 0);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public void SynchronousDeleteWithASuppliedHolonObjectUsesTheStoredRecordNotTheClaimedOwner()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var forged = new STARHolon { Id = victim.Id, Name = "forged", CreatedByAvatarId = AvatarB };
        forged.STARNETDNA = new STARNETDNA { Id = victim.Id, CreatedByAvatarId = AvatarB };
        var result = world.ManagerFor(AvatarB).Delete(AvatarB, forged, 0);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task OwnerCanStillDeleteTheirOwnRecord()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon");

        var result = await world.ManagerFor(AvatarA).DeleteAsync(AvatarA, record.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).DeletedByAvatarId.Should().Be(AvatarA);
    }

    [Fact]
    public void OwnerCanStillDeleteTheirOwnRecordSynchronously()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon");

        var result = world.ManagerFor(AvatarA).Delete(AvatarA, record.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).DeletedByAvatarId.Should().Be(AvatarA);
    }

    [Fact]
    public async Task OwnerCanDeleteTheirOwnInstalledAndDownloadedRecords()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon");
        var download = world.SeedDownloadedRecord(AvatarA);
        var installed = world.SeedInstalledRecord(AvatarA, record.Id, download.Id);

        var result = await world.ManagerFor(AvatarA).DeleteAsync(AvatarA, record.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).DeletedByAvatarId.Should().Be(AvatarA);
        world.Load(installed.Id).DeletedByAvatarId.Should().Be(AvatarA);
        world.Load(download.Id).DeletedByAvatarId.Should().Be(AvatarA);
    }

    // ---- create ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task CreateWithACallerChosenIdNeverOverwritesAnExistingHolon()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = new STARHolon { Id = victim.Id, Name = "overwritten by B" },
            CheckIfSourcePathExists = false
        };
        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "overwritten by B", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RuntimeRegistrationChecksTheExactPublishedOwnerAndReusesTheConfirmedTarget(bool broken)
    {
        using var world = new World();
        var manager = world.OappManager();
        var app = world.SeedOapp(AvatarA, broken);
        (await manager.DeployRuntimeAsync(AvatarB, app.Id, 1)).IsError.Should().BeTrue();
        (await manager.DeployRuntimeAsync(AvatarA, app.Id, 2)).IsError.Should().BeTrue();
        (await manager.LoadRuntimeAsync(AvatarA, app.Id, 1)).IsError.Should().BeTrue();
        world.RuntimeWrites.Should().BeEmpty();

        var deployment = await manager.DeployRuntimeAsync(AvatarA, app.Id, 1);
        deployment.IsError.Should().Be(broken, deployment.Message ?? "registration must be confirmed");
        world.RuntimeWrites.Should().Equal("queued", "running", broken ? "failed" : "done");
        var receipt = await manager.LoadRuntimeAsync(AvatarA, app.Id, 1);
        receipt.IsError.Should().BeFalse();
        receipt.Result.Should().Be(deployment.Result);
        receipt.Result.OwnerId.Should().Be(AvatarA);
        receipt.Result.OAPPId.Should().Be(app.Id);
        receipt.Result.Status.Should().Be(broken ? "failed" : "done");
        (await manager.LoadRuntimeAsync(AvatarB, app.Id, 1)).IsError.Should().BeTrue();
        if (broken) return;
        var repeated = await manager.DeployRuntimeAsync(AvatarA, app.Id, 1);
        repeated.Result.Should().Be(receipt.Result);
        world.RuntimeWrites.Should().HaveCount(3);
        var other = await manager.DeleteAsync(AvatarB, app, 1, deleteDownload: false, deleteInstall: false);
        other.IsError.Should().BeTrue();
        world.Load(receipt.Result.Id).DeletedDate.Should().Be(DateTime.MinValue);
        var removed = await manager.DeleteAsync(AvatarA, app, 1, deleteDownload: false, deleteInstall: false);
        removed.IsError.Should().BeFalse();
        world.Load(receipt.Result.Id).DeletedDate.Should().BeAfter(DateTime.MinValue);
    }

    // ---- throwaway in-memory world ------------------------------------------------------------------------------

    [Fact]
    public async Task RepairedOappResumesTheSameFailedRegistration()
    {
        using var world = new World();
        var manager = world.OappManager();
        var app = world.SeedOapp(AvatarA, broken: true);
        var failed = await manager.DeployRuntimeAsync(AvatarA, app.Id, 1);
        failed.IsError.Should().BeTrue();
        failed.Result.ErrorCode.Should().Be("OAPP_PACKAGE_UNCONFIRMED");
        (await manager.LoadRuntimeAsync(AvatarA, app.Id, 1)).Result.Should().Be(failed.Result);

        world.RestoreArchive(app);
        var resumed = await manager.DeployRuntimeAsync(AvatarA, app.Id, 1);
        resumed.IsError.Should().BeFalse();
        resumed.Result.Id.Should().Be(failed.Result.Id);
        world.RuntimeWrites.Should().Equal("queued", "running", "failed", "queued", "running", "done");
        (await manager.LoadRuntimeAsync(AvatarA, app.Id, 1)).Result.Should().Be(resumed.Result);
    }

    private sealed class PackageReader : OAPPManager
    {
        public PackageReader(IOASISStorageProvider provider, OASISDNA dna)
            : base(provider, AvatarA, new STARDNA(), dna) { }
        public Task<byte[]> ReadAsync(OAPP app) => LoadBoundPackageAsync(app);
        public void Store(OAPP app, string source) => StoreLocalPackage(app.STARNETDNA, source);
    }

    [Fact]
    public async Task RegistrationReadsTheSameServerArchiveAsTheDownloadAndRejectsChangedContent()
    {
        using var world = new World();
        var manager = world.OappManager();
        var app = world.SeedOapp(AvatarA, false);
        var root = System.IO.Directory.CreateTempSubdirectory();
        var previous = Environment.GetEnvironmentVariable("STARNET_PACKAGE_STORE");
        try
        {
            Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", root.FullName);
            var source = System.IO.Path.Combine(root.FullName, "test.zip");
            var bytes = app.PublishedSTARNETHolon;
            await System.IO.File.WriteAllBytesAsync(source, bytes);
            var dna = app.STARNETDNA;
            dna.Version = "1.0.0";
            dna.FileSize = bytes.LongLength;
            app.STARNETDNA = dna;
            app.PublishedSTARNETHolon = null;
            world.SaveRelease(app);
            manager.Store(app, source);
            var result = await manager.DeployRuntimeAsync(AvatarA, app.Id, 1);
            result.IsError.Should().BeFalse();
            result.Result.PackageSha256.Should().BeEquivalentTo(
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
            await System.IO.File.WriteAllBytesAsync(source, OAPPRuntimeTargetTests.Package(Guid.NewGuid()));
            manager.Store(app, source);
            (await manager.LoadRuntimeAsync(AvatarA, app.Id, 1)).IsError.Should().BeTrue();
            world.RuntimeWrites.Should().Equal("queued", "running", "done");
        }
        finally
        {
            Environment.SetEnvironmentVariable("STARNET_PACKAGE_STORE", previous);
            root.Delete(true);
        }
    }

    [Fact]
    public async Task ProviderReturnsIndependentPackageBytesForEveryTypedRead()
    {
        using var world = new World();
        var source = world.SeedOapp(AvatarA, false, bound: true);
        var key = nameof(OAPP.PublishedSTARNETHolon);
        var first = await world.ReadProviderAsync(source.Id);
        var bytes = Assert.IsType<byte[]>(first.Result.MetaData[key]);
        bytes.Should().Equal(source.PublishedSTARNETHolon);
        bytes[0] ^= 1;
        var second = await world.ReadProviderAsync(source.Id);
        Assert.IsType<byte[]>(second.Result.MetaData[key]).Should().Equal(source.PublishedSTARNETHolon);
    }

    [Fact]
    public async Task RuntimePackageLookupRequiresTheExactOwnerVersionBindingAndSize()
    {
        using var world = new World();
        var reader = world.Reader();
        var stored = world.SeedOapp(AvatarA, false, bound: true);
        var release = (OAPP)world.Load(stored.Id);
        release.PublishedSTARNETHolon = null;
        (await reader.ReadAsync(release)).Should().Equal(stored.PublishedSTARNETHolon);

        release.ProviderUniqueStorageKey[ProviderType.MongoDBOASIS] = "other";
        (await reader.ReadAsync(release)).Should().BeNull();
        release.ProviderUniqueStorageKey[ProviderType.MongoDBOASIS] = "owned";
        var dna = release.STARNETDNA;
        dna.FileSize++;
        release.STARNETDNA = dna;
        (await reader.ReadAsync(release)).Should().BeNull();
        dna.FileSize--;
        dna.VersionSequence++;
        release.STARNETDNA = dna;
        (await reader.ReadAsync(release)).Should().BeNull();
        dna.VersionSequence--;
        release.CreatedByAvatarId = AvatarB;
        dna.CreatedByAvatarId = AvatarB;
        release.STARNETDNA = dna;
        (await reader.ReadAsync(release)).Should().BeNull();
    }

    private sealed class World : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore };

        public World()
        {
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 5, ProviderMethodCallTimeOutSeconds = 10 }
                }
            };
            ProviderManager.Instance.OASISDNA = dna;
            // The manager registers providers process-wide by type; drop any earlier test's instance so this world's store is the one used.
            ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
            ProviderManager.Instance.DefaultGlobalStorageProvider = null;
            ProviderManager.Instance.OverrideProviderType = false;
            Dna = dna;

            _provider.SetupAllProperties();
            _provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
            _provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
            _provider.Object.ProviderName = "starnet-ownership-test";
            _provider.Object.IsProviderActivated = true;
            _provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            _provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));

            _provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            _provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            _provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            // Test holons have no stored children.
            _provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            _provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));
            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));
        }

        public OASISDNA Dna { get; }

        public RuntimeManager RuntimeWithEmptyTypeCollection()
        {
            _provider.Setup(x => x.LoadAllHolons(HolonType.Runtime, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(),
                    It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => new OASISResult<IEnumerable<IHolon>>(Array.Empty<IHolon>()) { IsLoaded = true });
            _provider.Setup(x => x.LoadAllHolonsAsync(HolonType.Runtime, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(),
                    It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(Array.Empty<IHolon>()) { IsLoaded = true });
            return new RuntimeManager(_provider.Object, AvatarA, new STARDNA(), Dna);
        }

        public RuntimeRecord SeedRuntime(bool active, bool published)
        {
            var runtime = new RuntimeRecord { Id = Guid.NewGuid(), Name = "Runtime", CreatedByAvatarId = AvatarA, IsActive = active };
            runtime.MetaData["STARNETHolonId"] = runtime.Id.ToString();
            runtime.MetaData["Active"] = active ? "1" : "0";
            runtime.STARNETDNA = new STARNETDNA
            {
                Id = runtime.Id, Name = runtime.Name, CreatedByAvatarId = AvatarA, PublishedOnSTARNET = published,
                PublishedOn = published ? DateTime.UtcNow : DateTime.MinValue, Version = "2.3.4", VersionSequence = 1
            };
            return Seed(runtime);
        }

        public List<string> RuntimeWrites { get; } = new();

        public PackageReader OappManager()
        {
            _provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), HolonType.Custom, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) =>
                    new OASISResult<IEnumerable<IHolon>>(Query(t, new()).Result.Where(h => h.ParentHolonId == id).ToList()));
            return Reader();
        }

        public void RestoreArchive(OAPP app)
        {
            app.PublishedSTARNETHolon = OAPPRuntimeTargetTests.Package(app.Id);
            Put(app);
        }

        public Task<OASISResult<IHolon>> ReadProviderAsync(Guid id) =>
            _provider.Object.LoadHolonAsync(id, false, true, 0, true, false, 0);

        public void SaveRelease(OAPP app) => Put(app);

        public PackageReader Reader() => new(_provider.Object, Dna);

        public OAPP SeedOapp(Guid owner, bool broken, bool bound = false)
        {
            var app = new OAPP { Id = Guid.NewGuid(), CreatedByAvatarId = owner, Name = "forms", Description = "sample", IsActive = true };
            app.MetaData["STARNETHolonId"] = app.Id.ToString();
            app.STARNETDNA = new STARNETDNA { Id = app.Id, Name = app.Name, CreatedByAvatarId = owner,
                PublishedOnSTARNET = true, PublishedOn = DateTime.UtcNow, VersionSequence = 1 };
            app.PublishedSTARNETHolon = OAPPRuntimeTargetTests.Package(broken ? Guid.NewGuid() : app.Id);
            if (bound)
            {
                app.ProviderUniqueStorageKey = new Dictionary<ProviderType, string> { [ProviderType.MongoDBOASIS] = "owned" };
                var dna = app.STARNETDNA;
                dna.Version = "1.0.0";
                dna.PublishedProviderType = nameof(ProviderType.MongoDBOASIS);
                dna.FileSize = app.PublishedSTARNETHolon.LongLength;
                app.STARNETDNA = dna;
            }
            return Seed(app);
        }

        public STARHolonManager ManagerFor(Guid avatarId) => new(_provider.Object, avatarId, new STARDNA(), Dna);

        public bool Contains(Guid id) => _store.ContainsKey(id);
        public string Snapshot(Guid id) => _store[id].Json;
        public Holon Load(Guid id) => (Holon)ReadSnapshot(_store[id]);

        private static IHolon ReadSnapshot((Type Type, string Json) entry)
        {
            var row = (IHolon)JsonConvert.DeserializeObject(entry.Json, entry.Type, Json)!;
            // A typed Data load maps base holon fields and custom property metadata.
            // Restore binary values from the provider snapshot after its JSON round trip.
            if (row is OAPP app && app.PublishedSTARNETHolon is { } bytes)
                app.MetaData[nameof(app.PublishedSTARNETHolon)] = bytes;
            return row;
        }

        private IHolon Put(IHolon holon)
        {
            if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
            if (holon.CustomHolonType == "STAR.OAPP.RuntimeTarget.v1")
                RuntimeWrites.Add(JsonConvert.DeserializeObject<NextGenSoftware.OASIS.API.ONODE.Core.Objects.OAPPRuntimeTarget>(
                    holon.MetaData["runtimeTarget"].ToString()!)!.Status);
            _store[holon.Id] = (holon.GetType(), JsonConvert.SerializeObject(holon, Json));
            return holon;
        }

        private OASISResult<IHolon> LoadById(Guid id) =>
            _store.TryGetValue(id, out var e)
                ? new OASISResult<IHolon>(ReadSnapshot(e))
                : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };

        private OASISResult<IEnumerable<IHolon>> Query(HolonType type, Dictionary<string, string> meta)
        {
            var hits = new List<IHolon>();
            foreach (var e in _store.Values)
            {
                var h = ReadSnapshot(e);
                if (type != HolonType.All && h.HolonType != type) continue;
                if (meta.All(kv => h.MetaData != null && h.MetaData.TryGetValue(kv.Key, out var v) && v?.ToString() == kv.Value))
                    hits.Add(h);
            }
            return new OASISResult<IEnumerable<IHolon>>(hits);
        }

        public Holon SeedOrdinaryHolon(Guid owner, string name) =>
            Seed(new Holon { Id = Guid.NewGuid(), Name = name, HolonType = HolonType.Holon, CreatedByAvatarId = owner });

        public STARHolon SeedStarHolon(Guid owner, string name, bool published = false, bool? active = null, Guid? metadataCreator = null, bool deleted = false)
        {
            var holon = new STARHolon { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
            holon.MetaData["STARNETHolonId"] = holon.Id.ToString();
            holon.MetaData["VersionSequence"] = 1;
            holon.MetaData["CreatedByAvatarId"] = (metadataCreator ?? owner).ToString();
            if (deleted) holon.DeletedDate = DateTime.UtcNow;
            if (active.HasValue)
            {
                holon.IsActive = active.Value;
                holon.MetaData["Active"] = active.Value ? "1" : "0";
            }
            holon.STARNETDNA = new STARNETDNA { Id = holon.Id, Name = name, CreatedByAvatarId = owner, PublishedOnSTARNET = published, PublishedOn = published ? DateTime.UtcNow : DateTime.MinValue, VersionSequence = 1 };
            return Seed(holon);
        }

        public STARHolon SeedRelease(Guid owner, string version, int sequence, Guid? series = null, bool published = true)
        {
            var record = SeedStarHolon(owner, "Release", published, active: true);
            record.MetaData["STARNETHolonId"] = (series ?? record.Id).ToString();
            record.MetaData["VersionSequence"] = sequence;
            record.MetaData["Version"] = version;
            // The setter persists the DNA JSON that provider reads reconstruct.
            var dna = record.STARNETDNA;
            dna.Id = series ?? record.Id;
            dna.Version = version;
            dna.VersionSequence = sequence;
            record.STARNETDNA = dna;
            return Seed(record);
        }

        public Plugin SeedPlugin(Guid owner, string name)
        {
            var plugin = new Plugin { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
            plugin.MetaData["STARNETHolonId"] = plugin.Id.ToString();
            plugin.STARNETDNA = new STARNETDNA { Id = plugin.Id, Name = name, CreatedByAvatarId = owner };
            return Seed(plugin);
        }

        public DownloadedHolon SeedDownloadedRecord(Guid downloadedBy) =>
            Seed(WithMeta(new DownloadedHolon { Id = Guid.NewGuid(), Name = "downloaded", DownloadedBy = downloadedBy, CreatedByAvatarId = downloadedBy }, "DownloadedBy", downloadedBy.ToString()));

        private static T WithMeta<T>(T holon, string key, string value) where T : IHolon { holon.MetaData[key] = value; return holon; }

        public InstalledHolon SeedInstalledRecord(Guid installedBy, Guid starnetHolonId, Guid downloadedHolonId)
        {
            var installed = new InstalledHolon { Id = Guid.NewGuid(), Name = "installed", InstalledBy = installedBy, CreatedByAvatarId = installedBy, DownloadedSTARNETHolonId = downloadedHolonId };
            // [CustomOASISProperty] values are persisted in MetaData, which is what a real provider hands back.
            installed.MetaData["InstalledBy"] = installedBy.ToString();
            installed.MetaData["DownloadedSTARNETHolonId"] = downloadedHolonId.ToString();
            installed.MetaData["STARNETHolonId"] = starnetHolonId.ToString();
            installed.MetaData["VersionSequence"] = 0;
            return Seed(installed);
        }

        private T Seed<T>(T holon) where T : IHolon { Put(holon); return holon; }

        public void Dispose() { }
    }
}
