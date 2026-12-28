using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using Newtonsoft.Json.Converters;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers.Base;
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

    // ---- graph writes: a save stores the caller's editable fields, never the caller's graph or DNA ------------------

    private static STARHolon BodyOf(STARHolon stored, Action<STARHolon> change)
    {
        // What a client sends: the record as JSON, edited.
        var body = JsonConvert.DeserializeObject<STARHolon>(JsonConvert.SerializeObject(stored, new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore }))!;
        change(body);
        return body;
    }

    [Fact]
    public async Task UpdateWithAForeignChildIdIsRefused()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var before = world.Snapshot(victim.Id);
        var body = BodyOf(mine, h => h.Children = new List<IHolon> { new Holon { Id = victim.Id, Name = "overwritten by B" } });

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        world.Snapshot(victim.Id).Should().Be(before);
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, result.Message);
    }

    [Fact]
    public void SynchronousUpdateWithAForeignChildIdDoesNotWriteTheForeignHolon()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var before = world.Snapshot(victim.Id);
        var body = BodyOf(mine, h => h.Children = new List<IHolon> { new Holon { Id = victim.Id, Name = "overwritten by B" } });

        world.ManagerFor(AvatarB).Update(AvatarB, body);

        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task UpdateWithANewChildCreatesItAsTheCallers()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var newChild = new Holon { Id = Guid.NewGuid(), Name = "smuggled in" };
        var body = BodyOf(mine, h => h.Children = new List<IHolon> { newChild });

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
        world.Contains(newChild.Id).Should().BeTrue();
    }

    [Fact]
    public async Task UpdateKeepsTheStoredDnaAuthorPublishStateAndDownloads()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var body = BodyOf(mine, h =>
        {
            h.STARNETDNA.CreatedByAvatarId = AvatarA;
            h.STARNETDNA.CreatedByAvatarUsername = "victim";
            h.STARNETDNA.PublishedOnSTARNET = true;
            h.STARNETDNA.PublishedOn = DateTime.UtcNow;
            h.STARNETDNA.PublishedByAvatarId = AvatarA;
            h.STARNETDNA.Downloads = 9999;
            h.STARNETDNA.TotalDownloads = 9999;
            h.STARNETDNA.Installs = 9999;
            h.STARNETDNA.PackageSHA256 = new string('a', 64);
            h.MetaData["CreatedByAvatarId"] = AvatarA.ToString();
            h.MetaData["Active"] = "1";
            h.MetaData["VersionSequence"] = 99;
            h.Name = "renamed";
        });

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
        var stored = world.Load(mine.Id);
        var dna = ((STARHolon)stored).STARNETDNA;
        stored.Name.Should().Be("renamed");
        dna.CreatedByAvatarId.Should().Be(AvatarB);
        dna.PublishedOnSTARNET.Should().BeFalse();
        dna.PublishedOn.Should().Be(DateTime.MinValue);
        dna.PublishedByAvatarId.Should().Be(Guid.Empty);
        dna.Downloads.Should().Be(0);
        dna.TotalDownloads.Should().Be(0);
        dna.Installs.Should().Be(0);
        dna.PackageSHA256.Should().BeNullOrEmpty();
        stored.MetaData["CreatedByAvatarId"]?.ToString().Should().NotBe(AvatarA.ToString());
        stored.MetaData["VersionSequence"].ToString().Should().Be("1");
    }

    [Fact]
    public void SynchronousUpdateKeepsTheStoredDnaAuthorAndPublishState()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var body = BodyOf(mine, h =>
        {
            h.STARNETDNA.CreatedByAvatarId = AvatarA;
            h.STARNETDNA.PublishedOnSTARNET = true;
            h.STARNETDNA.Downloads = 9999;
            h.Name = "renamed";
        });

        var result = world.ManagerFor(AvatarB).Update(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
        var dna = ((STARHolon)world.Load(mine.Id)).STARNETDNA;
        dna.CreatedByAvatarId.Should().Be(AvatarB);
        dna.PublishedOnSTARNET.Should().BeFalse();
        dna.Downloads.Should().Be(0);
        world.Load(mine.Id).Name.Should().Be("renamed");
    }

    [Fact]
    public async Task UpdateKeepsThePublishedStateOfAPublishedRecord()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon", published: true);
        var storedPublishedOn = ((STARHolon)world.Load(mine.Id)).STARNETDNA.PublishedOn;
        var body = BodyOf(mine, h => { h.STARNETDNA.PublishedOn = DateTime.UtcNow.AddYears(5); h.STARNETDNA.Downloads = 5; h.Description = "edited"; });

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
        var stored = (STARHolon)world.Load(mine.Id);
        stored.Description.Should().Be("edited");
        stored.STARNETDNA.PublishedOn.Should().Be(storedPublishedOn);
        stored.STARNETDNA.Downloads.Should().Be(0);
        stored.STARNETDNA.PublishedOnSTARNET.Should().BeTrue();
    }

    [Fact]
    public async Task CreateWithAForeignChildIsRefused()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);
        var smuggled = new Holon { Id = Guid.NewGuid(), Name = "smuggled in" };
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = new STARHolon { Name = "mine", Children = new List<IHolon> { new Holon { Id = victim.Id, Name = "overwritten by B" }, smuggled } },
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, result.Message);
        world.Snapshot(victim.Id).Should().Be(before);
        world.Contains(smuggled.Id).Should().BeFalse("nothing is written when one holon is refused");
    }

    [Fact]
    public void SynchronousCreateWithAForeignChildIsRefused()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var result = world.ManagerFor(AvatarB).Create(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty,
            newHolon: new STARHolon { Name = "mine", Children = new List<IHolon> { new Holon { Id = victim.Id, Name = "overwritten by B" } } }, checkIfSourcePathExists: false);

        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, result.Message);
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task CreateIgnoresTheBodysDnaAuthorPublishDownloadAndHashFields()
    {
        using var world = new World();
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETDNA = new STARNETDNA
            {
                CreatedByAvatarId = AvatarA, CreatedByAvatarUsername = "victim", PublishedOnSTARNET = true, PublishedOn = DateTime.UtcNow,
                PublishedByAvatarId = AvatarA, PublishedByAvatarUsername = "victim", PublishedToCloud = true, PublishedPath = "/etc", Downloads = 999, TotalDownloads = 999,
                Installs = 999, TotalInstalls = 999, PackageSHA256 = new string('b', 64), PinataIPFSHash = "Qm", FileSize = 1, VersionSequence = 50, NumberOfVersions = 50
            },
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        var stored = (STARHolon)world.Load(result.Result.Id);
        var dna = stored.STARNETDNA;
        dna.CreatedByAvatarId.Should().Be(AvatarB);
        dna.CreatedByAvatarUsername.Should().NotBe("victim");
        dna.PublishedOnSTARNET.Should().BeFalse();
        dna.PublishedToCloud.Should().BeFalse();
        dna.PublishedOn.Should().Be(DateTime.MinValue);
        dna.PublishedByAvatarId.Should().Be(Guid.Empty);
        dna.PublishedPath.Should().BeNullOrEmpty();
        dna.Downloads.Should().Be(0);
        dna.TotalDownloads.Should().Be(0);
        dna.Installs.Should().Be(0);
        dna.TotalInstalls.Should().Be(0);
        dna.PackageSHA256.Should().BeNullOrEmpty();
        dna.PinataIPFSHash.Should().BeNullOrEmpty();
        dna.NumberOfVersions.Should().BeLessThan(2);
        stored.MetaData["CreatedByAvatarId"].ToString().Should().Be(AvatarB.ToString());
    }

    [Fact]
    public void SynchronousCreateIgnoresTheBodysDnaAuthorAndPublishFields()
    {
        using var world = new World();
        var spoofed = new STARNETDNA { CreatedByAvatarId = AvatarA, PublishedOnSTARNET = true, PublishedOn = DateTime.UtcNow, Downloads = 999, PackageSHA256 = new string('b', 64) };

        var result = world.ManagerFor(AvatarB).Create(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, STARNETDNA: spoofed, checkIfSourcePathExists: false);

        result.IsError.Should().BeFalse(result.Message);
        var dna = ((STARHolon)world.Load(result.Result.Id)).STARNETDNA;
        dna.CreatedByAvatarId.Should().Be(AvatarB);
        dna.PublishedOnSTARNET.Should().BeFalse();
        dna.Downloads.Should().Be(0);
        dna.PackageSHA256.Should().BeNullOrEmpty();
    }

    // ---- lifecycle calls change the stored record, never the copy they are given --------------------------------------

    [Theory]
    [InlineData("activate", false)]
    [InlineData("activate", true)]
    [InlineData("deactivate", false)]
    [InlineData("deactivate", true)]
    [InlineData("unpublish", false)]
    [InlineData("unpublish", true)]
    [InlineData("republish", false)]
    [InlineData("republish", true)]
    public async Task ALifecycleCallSavesOnlyItsOwnChangeToTheStoredRecord(string call, bool sync)
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var mine = world.SeedStarHolon(AvatarB, "B holon", published: true);
        var before = world.Snapshot(victim.Id);
        var copy = BodyOf(mine, h =>
        {
            h.Name = "renamed by the copy";
            h.Children = new List<IHolon> { new Holon { Id = victim.Id, Name = "overwritten by B" } };
            h.STARNETDNA.CreatedByAvatarId = AvatarA;
            h.STARNETDNA.Downloads = 9999;
        });
        var manager = world.ManagerFor(AvatarB);

        var result = (call, sync) switch
        {
            ("activate", false) => await manager.ActivateAsync(AvatarB, copy),
            ("activate", true) => manager.Activate(AvatarB, copy),
            ("deactivate", false) => await manager.DeactivateAsync(AvatarB, copy),
            ("deactivate", true) => manager.Deactivate(AvatarB, copy),
            ("unpublish", false) => await manager.UnpublishAsync(AvatarB, copy),
            ("unpublish", true) => manager.Unpublish(AvatarB, copy),
            ("republish", false) => await manager.RepublishAsync(AvatarB, copy),
            _ => manager.Republish(AvatarB, copy),
        };

        result.IsError.Should().BeFalse(result.Message);
        world.Snapshot(victim.Id).Should().Be(before);
        var stored = (STARHolon)world.Load(mine.Id);
        stored.Name.Should().Be("B holon");
        stored.STARNETDNA.CreatedByAvatarId.Should().Be(AvatarB);
        stored.STARNETDNA.Downloads.Should().Be(0);
        stored.MetaData["Active"].ToString().Should().Be(call is "deactivate" or "unpublish" ? "0" : "1");
    }

    [Fact]
    public async Task ALifecycleCallOnAnotherAvatarsRecordIsRefused()
    {
        using var world = new World();
        var theirs = world.SeedStarHolon(AvatarA, "A holon", published: true);
        var before = world.Snapshot(theirs.Id);

        var result = await world.ManagerFor(AvatarB).DeactivateAsync(AvatarB, BodyOf(theirs, _ => { }));

        result.IsError.Should().BeTrue();
        world.Snapshot(theirs.Id).Should().Be(before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALifecycleCallByDnaFindsTheRecordItNames(bool sync)
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon", published: true);
        var dna = (STARNETDNA)mine.STARNETDNA;
        var manager = world.ManagerFor(AvatarB);

        var result = sync ? manager.Deactivate(AvatarB, dna) : await manager.DeactivateAsync(AvatarB, dna);

        result.IsError.Should().BeFalse(result.Message);
        world.Load(mine.Id).MetaData["Active"].ToString().Should().Be("0");
    }

    // ---- the MetaData key a record reads its STARNETDNA from ---------------------------------------------------------

    private static STARNETDNA StoredDnaOf(World world, Guid id, string key = "STARHolonDNAJSON")
    {
        // What a provider keeps and loads: the DNA as JSON in the record's own MetaData key.
        var meta = Newtonsoft.Json.Linq.JObject.Parse(world.Snapshot(id))["MetaData"]!;
        return JsonConvert.DeserializeObject<STARNETDNA>(meta[key]!.ToString())!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateIgnoresADnaSentInTheRecordsOwnDnaKey(bool sync)
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var spoofed = new STARNETDNA { Id = mine.Id, Name = "B holon", CreatedByAvatarId = AvatarA, PublishedOnSTARNET = true, PublishedOn = DateTime.UtcNow, Downloads = 5000, VersionSequence = 1 };
        var body = BodyOf(mine, h => { h.Name = "renamed"; h.MetaData["STARHolonDNAJSON"] = JsonConvert.SerializeObject(spoofed); });
        var manager = world.ManagerFor(AvatarB);

        var result = sync ? manager.Update(AvatarB, body) : await manager.UpdateAsync(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
        var dna = StoredDnaOf(world, mine.Id);
        dna.CreatedByAvatarId.Should().Be(AvatarB);
        dna.PublishedOnSTARNET.Should().BeFalse();
        dna.Downloads.Should().Be(0);
        dna.Name.Should().Be("renamed");
    }

    // ---- create keeps the system's MetaData ---------------------------------------------------------------------------

    [Fact]
    public async Task CreateDropsTheSystemMetaDataKeysOfTheBody()
    {
        using var world = new World();
        var body = new STARHolon { Name = "mine" };
        body.MetaData["IsClone"] = true;
        body.MetaData["OriginalHolonId"] = Guid.NewGuid().ToString();
        body.MetaData["ClonedByAvatarId"] = AvatarA.ToString();
        body.MetaData["LatestVersion"] = "99";
        body.MetaData["Colour"] = "blue";
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA> { STARNETHolon = body, CheckIfSourcePathExists = false };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        var stored = world.Load(result.Result.Id);
        stored.MetaData.Keys.Should().NotContain(new[] { "IsClone", "OriginalHolonId", "ClonedByAvatarId", "LatestVersion" });
        stored.MetaData["Colour"].ToString().Should().Be("blue");
    }

    [Fact]
    public void SynchronousCreateKeepsTheSystemMetaDataOverTheSuppliedDependency()
    {
        using var world = new World();
        var dependency = new Dictionary<string, object>
        {
            ["CreatedByAvatarId"] = AvatarA.ToString(), ["Active"] = "0", ["VersionSequence"] = 99, ["STARNETHolonId"] = Guid.NewGuid().ToString(),
            ["PackageHolonId"] = Guid.NewGuid().ToString(), ["PackageHolonProviderType"] = "MongoDBOASIS", ["Colour"] = "blue"
        };

        var result = world.ManagerFor(AvatarB).Create(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, dependency, checkIfSourcePathExists: false);

        result.IsError.Should().BeFalse(result.Message);
        var stored = world.Load(result.Result.Id);
        stored.MetaData["CreatedByAvatarId"].ToString().Should().Be(AvatarB.ToString());
        stored.MetaData["Active"].ToString().Should().Be("1");
        stored.MetaData["VersionSequence"].ToString().Should().Be("1");
        stored.MetaData["STARNETHolonId"].ToString().Should().Be(result.Result.Id.ToString());
        stored.MetaData["Colour"].ToString().Should().Be("blue");
        var dna = StoredDnaOf(world, result.Result.Id);
        dna.MetaData.Should().NotContainKeys("PackageHolonId", "PackageHolonProviderType");
    }

    // Loading a record sets each property a MetaData key names, so a key naming a property the caller cannot change must not be stored.
    private static readonly string[] PropertyNamingKeys = { "Id", "ParentHolonId", "IsDeleted", "DeletedByAvatarId", "ModifiedByAvatarId", "Status" };

    private static void AddPropertyNamingKeys(IHolon holon)
    {
        holon.MetaData["Id"] = AvatarA.ToString();
        holon.MetaData["ParentHolonId"] = AvatarA.ToString();
        holon.MetaData["IsDeleted"] = "true";
        holon.MetaData["DeletedByAvatarId"] = AvatarA.ToString();
        holon.MetaData["PublishedSTARNETHolon"] = "e30=";
        holon.MetaData["ModifiedByAvatarId"] = AvatarA.ToString();
        holon.MetaData["Status"] = "Inactive";
        holon.MetaData["Colour"] = "blue";
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateDoesNotStoreMetaDataKeysThatNameProtectedProperties(bool sync)
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var body = BodyOf(mine, AddPropertyNamingKeys);
        var manager = world.ManagerFor(AvatarB);

        var result = sync ? manager.Update(AvatarB, body) : await manager.UpdateAsync(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
        var stored = world.Load(mine.Id);
        stored.MetaData.Keys.Should().NotContain(PropertyNamingKeys);
        // The save itself writes the published package key from the record's own property.
        (stored.MetaData.TryGetValue("PublishedSTARNETHolon", out var package) ? package?.ToString() : null).Should().NotBe("e30=");
        stored.MetaData["Colour"].ToString().Should().Be("blue");
    }

    [Fact]
    public async Task CreateDoesNotStoreMetaDataKeysThatNameProtectedProperties()
    {
        using var world = new World();
        var body = new STARHolon { Name = "mine" };
        AddPropertyNamingKeys(body);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA> { STARNETHolon = body, CheckIfSourcePathExists = false };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        var stored = world.Load(result.Result.Id);
        stored.MetaData.Keys.Should().NotContain(PropertyNamingKeys);
        // The save itself writes the published package key from the record's own property.
        (stored.MetaData.TryGetValue("PublishedSTARNETHolon", out var package) ? package?.ToString() : null).Should().NotBe("e30=");
        stored.MetaData["Colour"].ToString().Should().Be("blue");
    }

    // ---- edit takes only the editable DNA fields ------------------------------------------------------------------

    private static STARNETDNA SpoofedEdit(Guid id) => new()
    {
        Id = id, Name = "renamed", Description = "edited", CreatedByAvatarId = AvatarA, PublishedOnSTARNET = true, PublishedOn = DateTime.UtcNow,
        Downloads = 5000, Installs = 5000, Version = "9.9.9", VersionSequence = 9, PackageSHA256 = new string('e', 64),
        MetaData = new Dictionary<string, object> { ["PackageHolonId"] = Guid.NewGuid().ToString(), ["PackageHolonProviderType"] = "MongoDBOASIS", ["Colour"] = "blue" }
    };

    private static STARHolon StoredVersion(World world, Guid owner, Guid STARNETHolonId, string version, int sequence, char hash)
    {
        var holon = world.SeedStarHolon(owner, "versioned");
        holon.MetaData["STARNETHolonId"] = STARNETHolonId.ToString();
        holon.MetaData["VersionSequence"] = sequence;
        holon.MetaData["Active"] = "1";
        holon.STARNETDNA = new STARNETDNA { Id = STARNETHolonId, Name = "versioned", CreatedByAvatarId = owner, Version = version, VersionSequence = sequence, PackageSHA256 = new string(hash, 64) };
        world.Replace(holon);
        return holon;
    }

    [Fact]
    public async Task EditByIdChangesOnlyTheEditableDnaFields()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var before = StoredDnaOf(world, mine.Id);

        var result = await world.ManagerFor(AvatarB).EditAsync(mine.Id, SpoofedEdit(Guid.NewGuid()), AvatarB);

        result.IsError.Should().BeFalse(result.Message);
        result.Result.Should().NotBeNull();
        var dna = StoredDnaOf(world, mine.Id);
        dna.Id.Should().Be(mine.Id);
        dna.Name.Should().Be("renamed");
        dna.Description.Should().Be("edited");
        dna.CreatedByAvatarId.Should().Be(AvatarB);
        dna.PublishedOnSTARNET.Should().BeFalse();
        dna.Downloads.Should().Be(0);
        dna.Installs.Should().Be(0);
        dna.Version.Should().Be(before.Version);
        dna.VersionSequence.Should().Be(before.VersionSequence);
        dna.PackageSHA256.Should().Be(before.PackageSHA256);
        dna.MetaData.Should().ContainKey("Colour").And.NotContainKeys("PackageHolonId", "PackageHolonProviderType");
        world.Load(mine.Id).Name.Should().Be("renamed");
    }

    [Fact]
    public async Task EditWithTheCallersCopySavesTheStoredRecordOnly()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A's holon");
        var mine = world.SeedStarHolon(AvatarB, "B holon");
        var before = world.Snapshot(victim.Id);
        var body = BodyOf(mine, h => h.Children = new List<IHolon> { new Holon { Id = victim.Id, Name = "overwritten by B" } });

        var result = await world.ManagerFor(AvatarB).EditAsync(AvatarB, body, SpoofedEdit(mine.Id));

        result.IsError.Should().BeFalse(result.Message);
        world.Snapshot(victim.Id).Should().Be(before);
        StoredDnaOf(world, mine.Id).CreatedByAvatarId.Should().Be(AvatarB);
    }

    [Fact]
    public async Task EditOfAnotherAvatarsRecordIsRefused()
    {
        using var world = new World();
        var theirs = world.SeedStarHolon(AvatarA, "A holon");
        var before = world.Snapshot(theirs.Id);

        var result = await world.ManagerFor(AvatarB).EditAsync(AvatarB, BodyOf(theirs, _ => { }), SpoofedEdit(theirs.Id));

        result.IsError.Should().BeTrue();
        world.Snapshot(theirs.Id).Should().Be(before);
    }

    [Fact]
    public async Task EditKeepsEachVersionsOwnDna()
    {
        using var world = new World();
        Guid STARNETHolonId = Guid.NewGuid();
        var first = StoredVersion(world, AvatarB, STARNETHolonId, "1.0.0", 1, 'a');
        var second = StoredVersion(world, AvatarB, STARNETHolonId, "2.0.0", 2, 'b');
        var edit = SpoofedEdit(STARNETHolonId);
        edit.Version = "2.0.0";

        var result = await world.ManagerFor(AvatarB).EditAsync(AvatarB, world.Load(second.Id) as STARHolon, edit);

        result.IsError.Should().BeFalse(result.Message);
        var firstDna = StoredDnaOf(world, first.Id);
        firstDna.Name.Should().Be("renamed");
        firstDna.Version.Should().Be("1.0.0");
        firstDna.VersionSequence.Should().Be(1);
        firstDna.PackageSHA256.Should().Be(new string('a', 64));
        StoredDnaOf(world, second.Id).PackageSHA256.Should().Be(new string('b', 64));
    }

    [Fact]
    public async Task AddingASubQuestWithAnotherAvatarsIdIsRefused()
    {
        using var world = new World();
        world.SignIn(AvatarB, AvatarType.User);
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var parent = world.SeedQuest(AvatarB, "My quest");
        var before = world.Snapshot(other.Id);
        var parentBefore = world.Snapshot(parent.Id);

        var result = await world.QuestsFor(AvatarB).AddQuestAsync(AvatarB, parent.Id, new Quest { Id = other.Id, Name = "replaced" });

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
        world.Snapshot(parent.Id).Should().Be(parentBefore);
    }

    [Fact]
    public async Task CreateIsRefusedWhileTheIdLookupFails()
    {
        using var world = new World();
        world.SignIn(AvatarB, AvatarType.User);
        var id = Guid.NewGuid();
        world.FailingIds.Add(id);

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty,
            new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
            {
                STARNETHolon = new STARHolon { Id = id, Name = "mine" },
                CheckIfSourcePathExists = false
            });

        result.IsError.Should().BeTrue();
        world.Contains(id).Should().BeFalse();
    }

    [Fact]
    public async Task AFailedReadOfAChildRefusesAndWritesNothingEvenIfTheNextReadWorks()
    {
        using var world = new World();
        var child = world.SeedOrdinaryHolon(AvatarB, "My child");
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var before = world.Snapshot(child.Id);
        var mineBefore = world.Snapshot(mine.Id);
        var body = (STARHolon)world.Load(mine.Id);
        body.Children.Add(new Holon { Id = child.Id });
        world.FailOnceIds.Add(child.Id);

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.ErrorCode.Should().Be(CallerHolonWrites.LookupFailedCode, result.Message);
        world.Snapshot(child.Id).Should().Be(before);
        world.Snapshot(mine.Id).Should().Be(mineBefore);
    }

    [Fact]
    public async Task ASubQuestListNamingAnotherAvatarsQuestIsRefused()
    {
        using var world = new World();
        world.SignIn(AvatarB, AvatarType.User);
        var theirs = world.SeedQuest(AvatarA, "Their quest");
        var before = world.Snapshot(theirs.Id);
        var body = new Quest { Name = "mine" };
        body.Quests.Add(new Quest { Id = theirs.Id, Name = "replaced" });

        var result = await world.QuestsFor(AvatarB).CreateAsync(AvatarB, "mine", "", QuestType.MainQuest, string.Empty,
            new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<Quest, STARNETDNA> { STARNETHolon = body, CheckIfSourcePathExists = false });

        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode, result.Message);
        world.Snapshot(theirs.Id).Should().Be(before);
    }

    [Fact]
    public async Task ANewNestedHolonIsRecordedAsTheCallers()
    {
        using var world = new World();
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(new Holon { Id = Guid.NewGuid(), Name = "new child", CreatedByAvatarId = AvatarA });
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        body.Children[0].CreatedByAvatarId.Should().Be(AvatarB);
    }

    [Fact]
    public async Task AnOwnerCanStillUpdateARecordWithTheirOwnChild()
    {
        using var world = new World();
        var child = world.SeedOrdinaryHolon(AvatarB, "My child");
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var body = (STARHolon)world.Load(mine.Id);
        body.Children.Add(world.Load(child.Id));

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
    }

    [Fact]
    public async Task CreateRefusesANestedHolonOfAnotherAvatar()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(other.Id);

        var body = new STARHolon { Name = "mine" };
        body.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };
        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
    }

    [Fact]
    public async Task CreateSavesANestedHolonThatIsAlreadyTheirs()
    {
        using var world = new World();
        var child = new Holon { Id = world.SeedOrdinaryHolon(AvatarB, "My child").Id, Name = "child" };
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(child);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(result.Result.Id);
    }

    [Fact]
    public async Task CreateSavesANestedHolonWithAnUnusedId()
    {
        using var world = new World();
        var child = new Holon { Id = Guid.NewGuid(), Name = "child" };
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(child);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(result.Result.Id);
    }

    [Fact]
    public async Task CreateSavesANestedHolonWithNoId()
    {
        using var world = new World();
        var child = new Holon { Id = Guid.Empty, Name = "child" };
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(child);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(result.Result.Id);
    }

    [Fact]
    public async Task UpdateRefusesANestedHolonOfAnotherAvatar()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var before = world.Snapshot(other.Id);
        var mineBefore = world.Snapshot(mine.Id);

        var body = (STARHolon)world.Load(mine.Id);
        body.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
        world.Snapshot(mine.Id).Should().Be(mineBefore);
    }

    [Fact]
    public async Task UpdateSavesANestedHolonThatIsAlreadyTheirs()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var child = new Holon { Id = world.SeedOrdinaryHolon(AvatarB, "My child").Id, Name = "child" };
        var manager = world.ManagerFor(AvatarB);
        var loaded = await manager.LoadAsync(AvatarB, mine.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Children.Add(child);

        var result = await manager.UpdateAsync(AvatarB, loaded.Result);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(mine.Id);
    }

    [Fact]
    public async Task UpdateSavesANestedHolonWithAnUnusedId()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var child = new Holon { Id = Guid.NewGuid(), Name = "child" };
        var manager = world.ManagerFor(AvatarB);
        var loaded = await manager.LoadAsync(AvatarB, mine.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Children.Add(child);

        var result = await manager.UpdateAsync(AvatarB, loaded.Result);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(mine.Id);
    }

    [Fact]
    public async Task UpdateSavesANestedHolonWithNoId()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var child = new Holon { Id = Guid.Empty, Name = "child" };
        var manager = world.ManagerFor(AvatarB);
        var loaded = await manager.LoadAsync(AvatarB, mine.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Children.Add(child);

        var result = await manager.UpdateAsync(AvatarB, loaded.Result);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(mine.Id);
    }

    [Fact]
    public void SynchronousCreateAndUpdateRefuseAnotherAvatarsNestedHolon()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var before = world.Snapshot(other.Id);

        var created = new STARHolon { Name = "mine" };
        created.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var createResult = world.ManagerFor(AvatarB).Create(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty,
            newHolon: created, checkIfSourcePathExists: false);
        var updated = (STARHolon)world.Load(mine.Id);
        updated.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var updateResult = world.ManagerFor(AvatarB).Update(AvatarB, updated);

        createResult.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        updateResult.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
    }

    [Fact]
    public async Task ASubQuestListMayNameAnotherAvatarsPublishedItemWithoutChangingIt()
    {
        using var world = new World();
        world.SignIn(AvatarB, AvatarType.User);
        var published = world.SeedStarHolon(AvatarA, "Their published template", published: true);
        var before = world.Snapshot(published.Id);
        var body = new Quest { Name = "mine" };
        var sent = new Quest { Id = published.Id, Name = "replaced", Description = "replaced" };
        sent.Quests.Add(new Quest { Name = "smuggled" });
        body.Quests.Add(sent);

        var result = await world.QuestsFor(AvatarB).CreateAsync(AvatarB, "mine", "", QuestType.MainQuest, string.Empty,
            new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<Quest, STARNETDNA> { STARNETHolon = body, CheckIfSourcePathExists = false });

        result.IsError.Should().BeFalse(result.Message);
        var link = body.Quests.Should().ContainSingle().Which;
        link.CreatedByAvatarId.Should().Be(AvatarA);
        link.Name.Should().Be("Their published template");
        link.Description.Should().NotBe("replaced");
        ((Quest)link).Quests.Should().BeEmpty();
        world.Snapshot(published.Id).Should().Be(before);
    }

    [Fact]
    public async Task AChildNamingAnotherAvatarsPublishedItemIsRefusedByName()
    {
        using var world = new World();
        var published = world.SeedStarHolon(AvatarA, "Their published template", published: true);
        var before = world.Snapshot(published.Id);
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(new Holon { Id = published.Id, Name = "replaced" });

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty,
            new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA> { STARNETHolon = body, CheckIfSourcePathExists = false });

        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        result.Message.Should().Contain(published.Id.ToString());
        world.Snapshot(published.Id).Should().Be(before);
    }

    // ---- throwaway in-memory world ------------------------------------------------------------------------------

    // ---- a chain the node does not name ----------------------------------------------------------------------

    private const string ChainRefusal = "only a Wizard can write to it";

    [Theory]
    [InlineData(ProviderType.SolanaOASIS, ProviderCategory.Blockchain, false, true)]
    [InlineData(ProviderType.SolanaOASIS, ProviderCategory.Blockchain, true, false)]
    [InlineData(ProviderType.IPFSOASIS, ProviderCategory.StorageAndNetwork, false, false)]
    [InlineData(ProviderType.MongoDBOASIS, ProviderCategory.Storage, false, false)]
    public async Task OnlyAWizardMayCreateEditCloneOrSaveOnAChainTheNodeDoesNotName(
        ProviderType store, ProviderCategory category, bool wizard, bool refused)
    {
        using var world = new World(hyperDriveV2: true);
        world.AddStore(store, category);
        world.SignIn(AvatarA, wizard ? AvatarType.Wizard : AvatarType.User);
        var seeded = world.SeedStarHolon(AvatarA, "A holon");
        var manager = world.ManagerFor(AvatarA);

        var outcomes = new Dictionary<string, (bool Error, string Message)>();
        void Record<T>(string route, OASISResult<T> result) => outcomes[route] = (result.IsError, result.Message ?? "");

        Record("create", await manager.CreateAsync(AvatarA, "New", "New holon", HolonType.Holon, "", providerType: store));
        Record("edit", await manager.EditAsync(AvatarA, seeded,
            new STARNETDNA { Id = seeded.Id, Name = "A holon", Description = "Edited", CreatedByAvatarId = AvatarA, VersionSequence = 1 }, store)); // an edit that changes nothing writes nothing
        Record("clone", await manager.CloneAsync(AvatarA, seeded.Id, "Copy", store));
        Record("COSMIC save", await new CosmicSaves(world.Store, AvatarA, world.Dna)
            .Save(new Holon { Name = "A record", HolonType = HolonType.Holon }, AvatarA, store));

        foreach (var (route, outcome) in outcomes)
            outcome.Message.Contains(ChainRefusal).Should().Be(refused,
                $"{route} (error {outcome.Error}, {world.WritesTo(store)} writes to {store}): {outcome.Message}");
        if (refused)
        {
            outcomes.Values.Should().OnlyContain(outcome => outcome.Error);
            world.WritesTo(store).Should().Be(0);
        }
        else
        {
            string.Join(" | ", outcomes.Where(o => o.Value.Error).Select(o => o.Key + ": " + o.Value.Message)).Should().BeEmpty();
            world.WritesTo(store).Should().BeGreaterThan(0);
        }
    }

    private sealed class CosmicSaves : COSMICManagerBase
    {
        public CosmicSaves(IOASISStorageProvider store, Guid avatarId, OASISDNA dna) : base(store, avatarId, dna) { }

        public Task<OASISResult<Holon>> Save(Holon holon, Guid avatarId, ProviderType providerType) =>
            SaveHolonAsync<Holon>(holon, avatarId, providerType);
    }

    private sealed class World : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore, Converters = { new QuestConverter() } };

        private readonly Dictionary<ProviderType, Mock<IOASISStorageProvider>> _stores = new();
        private readonly IAvatar? _previousAvatar = OASISRequestContext.CurrentAvatar;
        private readonly Guid? _previousAvatarId = OASISRequestContext.CurrentAvatarId;
        private readonly bool _v2;
        private readonly OASISDNA? _holonDna, _avatarDna;

        public World(bool hyperDriveV2 = false)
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

            _stores[ProviderType.MongoDBOASIS] = _provider;
            Configure(_provider, ProviderType.MongoDBOASIS, ProviderCategory.Storage);
            ProviderManager.Instance.IsAutoFailOverEnabled = ProviderManager.Instance.IsAutoReplicationEnabled = ProviderManager.Instance.IsAutoLoadBalanceEnabled = false;
            ProviderManager.Instance.RegisterProvider(_provider.Object);
            ProviderManager.Instance.SetAndActivateCurrentStorageProvider(_provider.Object);
            typeof(AvatarManager).GetField("_instance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, null);
            if (hyperDriveV2)
            {
                dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
                ProviderManager.Instance.RegisterProvider(_provider.Object);
                ProviderManager.Instance.SetAndActivateCurrentStorageProvider(ProviderType.MongoDBOASIS);
                _v2 = true;
                (_holonDna, _avatarDna) = (HolonManager.Instance.OASISDNA, AvatarManager.Instance.OASISDNA);
                HolonManager.Instance.OASISDNA = dna;
                AvatarManager.Instance.OASISDNA = dna;
            }
        }

        private void Configure(Mock<IOASISStorageProvider> provider, ProviderType type, ProviderCategory category)
        {
            provider.SetupAllProperties();
            provider.Object.ProviderType = new EnumValue<ProviderType>(type);
            provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(category);
            provider.Object.ProviderName = "starnet-ownership-test";
            provider.Object.IsProviderActivated = true;
            provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));

            provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            // Test holons have no stored children.
            provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));
            provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));

            OASISResult<IAvatar> Caller(Guid id) => new(new Avatar { Id = id, Username = "author", Email = "author@example.org", AvatarType = new EnumValue<AvatarType>(AvatarType.User) }) { IsLoaded = true };
            provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => Caller(id));
            provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => Caller(id));
        }

        public IOASISStorageProvider Store => _provider.Object;

        /// <summary>Registers another store over the same records; the Mongo store is already there.</summary>
        public void AddStore(ProviderType type, ProviderCategory category)
        {
            if (_stores.ContainsKey(type)) return;
            var added = _stores[type] = new Mock<IOASISStorageProvider>();
            Configure(added, type, category);
            ProviderManager.Instance.UnRegisterProvider(type);
            ProviderManager.Instance.RegisterProvider(added.Object);
        }

        public int WritesTo(ProviderType type) => _stores[type].Invocations.Count(call => call.Method.Name.StartsWith("SaveHolon"));

        public void SignIn(Guid avatarId, AvatarType type)
        {
            OASISRequestContext.CurrentAvatarId = avatarId;
            OASISRequestContext.CurrentAvatar = new Avatar { Id = avatarId, AvatarType = new EnumValue<AvatarType>(type) };
        }

        public OASISDNA Dna { get; }

        public STARHolonManager ManagerFor(Guid avatarId) => new(_provider.Object, avatarId, new STARDNA(), Dna);

        public bool Contains(Guid id) => _store.ContainsKey(id);

        public HashSet<Guid> FailingIds { get; } = new();
        public HashSet<Guid> FailOnceIds { get; } = new();

        public QuestManager QuestsFor(Guid avatarId) => new(_provider.Object, avatarId, new STARDNA(), Dna);

        public Quest SeedQuest(Guid owner, string name)
        {
            var quest = new Quest { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
            quest.MetaData["STARNETHolonId"] = quest.Id.ToString();
            quest.MetaData["VersionSequence"] = 1;
            quest.STARNETDNA = new STARNETDNA { Id = quest.Id, Name = name, CreatedByAvatarId = owner, VersionSequence = 1 };
            return Seed(quest);
        }

        private sealed class QuestConverter : CustomCreationConverter<IQuest>
        {
            public override IQuest Create(Type objectType) => new Quest();
        }
        public void Replace(IHolon holon) => Put(holon);
        public string Snapshot(Guid id) => _store[id].Json;
        public Holon Load(Guid id) => (Holon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;

        // Like a real provider, a save with saveChildren stores the children of the graph it is given too.
        private IHolon Put(IHolon holon, bool saveChildren = false, bool recursive = false)
        {
            if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
            _store[holon.Id] = (holon.GetType(), JsonConvert.SerializeObject(holon, Json));
            if (saveChildren && holon.Children != null)
                foreach (var child in holon.Children)
                    if (child != null) Put(child, recursive, recursive);
            return holon;
        }

        private OASISResult<IHolon> LoadById(Guid id) =>
            FailingIds.Contains(id) || FailOnceIds.Remove(id) ? new OASISResult<IHolon> { IsError = true, Message = "The store did not answer." } :
            _store.TryGetValue(id, out var e)
                ? new OASISResult<IHolon>((IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!)
                : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };

        private OASISResult<IEnumerable<IHolon>> Query(HolonType type, Dictionary<string, string> meta)
        {
            var hits = new List<IHolon>();
            foreach (var e in _store.Values)
            {
                var h = (IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!;
                if (type != HolonType.All && h.HolonType != type) continue;
                if (meta.All(kv => h.MetaData != null && h.MetaData.TryGetValue(kv.Key, out var v) && v?.ToString() == kv.Value))
                    hits.Add(h);
            }
            return new OASISResult<IEnumerable<IHolon>>(hits);
        }

        public Holon SeedOrdinaryHolon(Guid owner, string name) =>
            Seed(new Holon { Id = Guid.NewGuid(), Name = name, HolonType = HolonType.Holon, CreatedByAvatarId = owner });

        public STARHolon SeedStarHolon(Guid owner, string name, bool published = false)
        {
            var holon = new STARHolon { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
            holon.MetaData["STARNETHolonId"] = holon.Id.ToString();
            holon.MetaData["VersionSequence"] = 1;
            holon.STARNETDNA = new STARNETDNA { Id = holon.Id, Name = name, CreatedByAvatarId = owner, PublishedOnSTARNET = published, PublishedOn = published ? DateTime.UtcNow : DateTime.MinValue, VersionSequence = 1 };
            return Seed(holon);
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

        // A seeded record is one a provider has already stored: version 1 and no longer new.
        private T Seed<T>(T holon) where T : IHolon { holon.Version = 1; holon.VersionId = Guid.NewGuid(); holon.IsNewHolon = false; Put(holon); return holon; }

        public void Dispose()
        {
            OASISRequestContext.CurrentAvatar = _previousAvatar;
            OASISRequestContext.CurrentAvatarId = _previousAvatarId;
            foreach (var type in _stores.Keys.Where(type => type != ProviderType.MongoDBOASIS))
                ProviderManager.Instance.UnRegisterProvider(type);
            if (_v2)
                (HolonManager.Instance.OASISDNA, AvatarManager.Instance.OASISDNA) = (_holonDna!, _avatarDna!);
        }
    }
}
