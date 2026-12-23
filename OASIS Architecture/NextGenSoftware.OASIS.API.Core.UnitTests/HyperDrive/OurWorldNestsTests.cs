using FluentAssertions;
using Moq;
using System.IdentityModel.Tokens.Jwt;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Services;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    [Fact]
    public void CrossTimeDoesNotExposeLocationOrAllowExpiredTurns()
    {
        var gate=new CrossTimeManager.Gate();
        var actor=Guid.NewGuid();
        var park=new PlaceVisitRecord { Id=Guid.NewGuid(), PlaceId="private-park-id", Category="Park" };
        var cmd=new CrossTimeCommand { SessionId=Guid.NewGuid(), Action="Open", OperationId=Guid.NewGuid(), VisitId=park.Id };
        var now=DateTime.UtcNow;
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,actor,cmd,null,now));
        var view=CrossTimeManager.Apply(gate,actor,cmd,park,now);
        var json=Newtonsoft.Json.JsonConvert.SerializeObject(view);
        Assert.DoesNotContain(park.PlaceId,json);
        Assert.DoesNotContain(actor.ToString(),json);
        Assert.DoesNotContain(park.Id.ToString(),json);
        cmd.Revision=view.Revision;
        cmd.Action="Align";
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,actor,cmd,park,now));
        cmd.OperationId=Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,actor,cmd,park,now.AddMinutes(20)));
        cmd.Action="Read";
        Assert.Equal("Expired",CrossTimeManager.Apply(gate,actor,cmd,null,now.AddMinutes(20)).Stage);
    }

    [Fact]
    public void CrossTimeRolesReplaysAndDelayedDiscovery()
    {
        var keeper=Guid.NewGuid();
        var guide=Guid.NewGuid();
        var session=Guid.NewGuid();
        var gate=new CrossTimeManager.Gate();
        var now=DateTime.UtcNow;
        var park=new PlaceVisitRecord { Id=Guid.NewGuid(), PlaceId="park", Category="Park" };
        CrossTimeCommand Command(string action) => new CrossTimeCommand {
            SessionId=session, OperationId=Guid.NewGuid(), Action=action, Revision=gate.Revision, VisitId=park.Id };
        CrossTimeView Turn(Guid actor,string action) => CrossTimeManager.Apply(gate,actor,Command(action),park,now);
        Turn(keeper,"Open");
        Assert.Throws<InvalidOperationException>(()=>Turn(guide,"Read"));
        var stale=Command("Align");
        Turn(guide,"Join");
        Assert.Throws<InvalidOperationException>(()=>CrossTimeManager.Apply(gate,keeper,stale,park,now));
        Assert.Throws<InvalidOperationException>(()=>Turn(Guid.NewGuid(),"Join"));
        Assert.Throws<InvalidOperationException>(()=>Turn(guide,"Align"));
        Turn(keeper,"Ready");
        Turn(keeper,"Align");
        Turn(guide,"Divert");
        Turn(keeper,"Power");
        Turn(keeper,"TreeHelp");
        Turn(keeper,"Lift");
        Turn(guide,"Forge");
        Turn(guide,"Bury");
        now=now.AddDays(5);
        park.PlaceId="wrong";
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"Unearth"));
        park.PlaceId="park";
        var claim=Command("Unearth");
        var first=CrossTimeManager.Apply(gate,keeper,claim,park,now);
        Assert.True(first.HasBlueprint);
        Assert.Equal(first.Revision,CrossTimeManager.Apply(gate,keeper,claim,null,now).Revision);
        Assert.True(Turn(guide,"Read").Bloomed);
        Assert.Throws<InvalidOperationException>(()=>Turn(guide,"FindKey"));
        park.Category="Forest";
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"FindKey"));
        park.Category="Park";
        Assert.True(Turn(keeper,"FindKey").KeyCollected);
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"FindKey"));
        Assert.Throws<InvalidOperationException>(()=>Turn(keeper,"Unearth"));
    }

    [Fact]
    public void WarmthCountsOnlyConsecutiveChecks()
    {
        var now = DateTime.UtcNow;
        var nest = new PetNest { ReadyUtc = now.AddMinutes(10) };
        nest.Warm(now);
        nest.Warm(now.AddSeconds(30));
        nest.Warm(now.AddSeconds(30));
        nest.Warm(now.AddMinutes(5));
        nest.ReadyUtc.Should().Be(now.AddSeconds(570));
    }

    [Fact]
    public async Task OurWorldNestUsesActiveVisitsAndHatchesOnlyOnce()
    {
        var avatarId = Guid.NewGuid();
        IHolon stored = new Holon { MetaData = new Dictionary<string, object>() };
        var dna = CreateDna(HyperDriveModes.V2);
        var providerManager = new ProviderManager(null, dna);
        var provider = CreateActiveProvider(ProviderType.IPFSOASIS, "isolated-eggs-durable");
        provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        DeclareLeafChildReadContract(provider);
        provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), false, true, 0, true, false, 0))
            .ReturnsAsync((Guid id, bool children, bool recursive, int depth, bool keepGoing, bool native, int version) => new OASISResult<IHolon>(LeafSettingsObservation(id,stored)));
        provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), false, true, 0, true, false))
            .ReturnsAsync((IHolon holon, bool _, bool _, int _, bool _, bool _) =>
            {
                stored = holon;
                return new OASISResult<IHolon>(holon) { IsSaved = true };
            });
        providerManager.RegisterProvider(provider.Object).Should().BeTrue();
        providerManager.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();

        var settings = new HolonManager(null,dna,providerManager);
        var visits = Enumerable.Range(1,4).Select(i => new PlaceVisitRecord {
            Id=Guid.NewGuid(), PlaceId="park"+i, Category="Park", VisitedUtc=DateTime.UtcNow }).ToList();
        var saved = await settings.SaveSettingsAsync(avatarId,"karma",new Dictionary<string,object> {
            ["placeVisits.v1"] = Newtonsoft.Json.JsonConvert.SerializeObject(visits),
            ["activePlaces.v1"] = Newtonsoft.Json.JsonConvert.SerializeObject(visits.Select(v=>v.PlaceId)) });
        saved.Result.Should().BeTrue();
        EggsManager Restart() => new EggsManager(null,dna,providerManager);
        Task<OASISResult<Egg>> Collect(Guid visit) => Restart().DiscoverEggAsync(avatarId,
            EggType.Bronze,"Egg",visit,"Our World Nest",EggDiscoveryMethod.OurWorldNest);
        (await Collect(Guid.NewGuid())).IsError.Should().BeTrue();
        var egg = (await Collect(visits[0].Id)).Result;
        egg.Nest.Size.Should().Be("Tiny");
        async Task<long> Points()
        {
            var board = await new CompetitionManager(null,dna,providerManager)
                .GetLeaderboardAsync(CompetitionType.EggCollection,SeasonType.Weekly);
            return board.Result.Single(r => r.AvatarId == avatarId).Score;
        }
        var score = await Points();
        score.Should().BePositive();
        (await Collect(visits[0].Id)).Result.Id.Should().Be(egg.Id);
        (await Points()).Should().Be(score);
        (await Restart().HatchEggAsync(avatarId,egg.Id)).IsError.Should().BeTrue();
        (await Collect(visits[1].Id)).IsError.Should().BeFalse();
        (await Collect(visits[2].Id)).IsError.Should().BeFalse();
        (await Collect(visits[3].Id)).IsError.Should().BeTrue();
        var collection = (await Restart().GetAllEggsAsync(avatarId)).Result;
        collection[0].Nest.ReadyUtc = DateTime.UtcNow.AddSeconds(-1);
        await settings.SaveSettingAsync(avatarId,"Eggs","collection",Newtonsoft.Json.JsonConvert.SerializeObject(collection));
        var results = await Task.WhenAll(Restart().HatchEggAsync(avatarId,egg.Id),Restart().HatchEggAsync(avatarId,egg.Id));
        results.Count(r=>r.IsSaved).Should().Be(1);
        var pet = (await Restart().GetAllEggsAsync(avatarId)).Result[0].HatchedPets.Single();
        pet.Element.Should().Be(egg.Nest.Element);
        pet.Id.Should().Be(egg.Id);
    }
}
