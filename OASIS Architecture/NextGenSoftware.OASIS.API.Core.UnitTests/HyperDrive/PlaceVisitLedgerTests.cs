using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;
public sealed partial class HyperDriveProviderExecutionTests
{
    [Fact]
    public void JournalReturnsOnlyDistinctKnownHabitatsInCardOrder()
    {
        var visits=new[]{"Shop","stream","PARK","Park","Forest"}.Select(category=>
            new PlaceVisitRecord{Category=category,Name="Private visit"});
        Assert.Equal(new[]{"Park","Forest","Lake","Stream"},KarmaManager.JournalUnlocks(visits,new[]{"Lake"}));
    }

    [Theory]
    [InlineData(false,"Beach")] [InlineData(true,"Beach")]
    [InlineData(false,"Yoga")] [InlineData(true,"Yoga")]
    public async Task PlaceVisitAndKarmaPersistTogetherAndReplayDoesNotRewardAgain(bool failSave,string category)
    {
        var stored=new Dictionary<Guid,string>();var provider=CreateActiveProvider(ProviderType.AWSOASIS,"place-visit-control");
        DeclareLeafChildReadContract(provider);
        OASISResult<IHolon> Read(Guid id)=>stored.TryGetValue(id,out var json)
            ?new OASISResult<IHolon>(StoredRecordJson.Deserialize<Holon>(json)){IsLoaded=true}
            :new OASISResult<IHolon>{IsError=true,ErrorCode=OASISResultErrorCodes.RecordNotFound};
        OASISResult<IHolon> Save(IHolon row)
        {
            if(failSave)return new(){IsError=true,Message="Owned storage outage"};
            stored[row.Id]=StoredRecordJson.Serialize(row);
            return new(StoredRecordJson.Deserialize<Holon>(stored[row.Id])){IsSaved=true,SavedCount=1};
        }
        provider.Setup(p=>p.LoadHolon(It.IsAny<Guid>(),false,true,0,true,false,0)).Returns((Guid id,bool a,bool b,int c,bool d,bool e,int f)=>Read(id));
        provider.Setup(p=>p.LoadHolonAsync(It.IsAny<Guid>(),false,true,0,true,false,0)).ReturnsAsync((Guid id,bool a,bool b,int c,bool d,bool e,int f)=>Read(id));
        foreach(var children in new[]{false,true})
        {
            provider.Setup(p=>p.SaveHolon(It.IsAny<IHolon>(),children,true,0,true,false)).Returns((IHolon row,bool a,bool b,int c,bool d,bool e)=>Save(row));
            provider.Setup(p=>p.SaveHolonAsync(It.IsAny<IHolon>(),children,true,0,true,false)).ReturnsAsync((IHolon row,bool a,bool b,int c,bool d,bool e)=>Save(row));
        }
        var dna=CreateDna(HyperDriveModes.V2);var providers=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoLoadBalanceEnabled=false,IsAutoReplicationEnabled=false};providers.RegisterProvider(provider.Object);
        var manager=new KarmaManager(provider.Object,dna,providers);var avatar=Guid.NewGuid();var firstId=Guid.NewGuid();
        IAvatarDetail profile=new AvatarDetail{Id=avatar};
        provider.Setup(p=>p.LoadAvatarDetailAsync(avatar,0)).ReturnsAsync(()=>new OASISResult<IAvatarDetail>(profile));
        provider.Setup(p=>p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail row)=>{profile=row;return new OASISResult<IAvatarDetail>(row){IsSaved=true,SavedCount=1};});
        var place=new PlaceVisitRecord{PlaceId="osm:node:123",Name="Owned "+category+" Venue",Category=category,Latitude=21,Longitude=-86};
        var first=await manager.ObservePlaceVisitAsync(avatar,place,true,firstId);
        if (failSave)
        {
            Assert.True(first.IsError, first.Message);
            Assert.Empty(stored);
            var historyAfterFailure = await manager.GetPlaceVisitsAsync(avatar);
            Assert.False(historyAfterFailure.IsError, historyAfterFailure.Message);
            Assert.Empty(historyAfterFailure.Result);
            Assert.Empty(stored);
            return;
        }
        // Beach visits earn on arrival. Walking into a class must never bypass attendance.
        bool timed=category=="Yoga";
        Assert.False(first.IsError,first.Message);Assert.Equal(timed?0:100,first.Result.Karma);
        var restarted=new KarmaManager(provider.Object,dna,providers);
        var replay=await restarted.ObservePlaceVisitAsync(avatar,place,true,firstId);Assert.Equal(firstId,replay.Result.Id);
        Assert.Null((await restarted.ObservePlaceVisitAsync(avatar,place,true,Guid.NewGuid())).Result);
        var departure=Guid.NewGuid();Assert.False((await restarted.ObservePlaceVisitAsync(avatar,place,false,departure)).IsError);
        var again=await restarted.ObservePlaceVisitAsync(avatar,place,true,Guid.NewGuid());Assert.Equal(timed?0:50,again.Result.Karma);Assert.False(again.Result.FirstVisit);
        await restarted.ObservePlaceVisitAsync(avatar,place,false,departure); // replaying an old departure cannot end a new visit.
        Assert.Single((await restarted.GetActivePlaceVisitsAsync(avatar)).Result);
        Assert.Equal(timed?0:150,(await restarted.GetKarmaAsync(avatar)).Result);
        Assert.Equal(timed?0:150,profile.Karma);
        if(timed)
        {
            Assert.False(profile.KarmaAkashicRecords?.Any()==true);
            Assert.Equal(60,KarmaManager.ActivityMinutes(category));
        }
        else
        {
            Assert.Equal(2,profile.KarmaAkashicRecords.Count);
            Assert.Contains(profile.KarmaAkashicRecords,a=>a.Karma==100);
            Assert.Contains(profile.KarmaAkashicRecords,a=>a.Karma==50);
        }
        var history=(await restarted.GetPlaceVisitsAsync(avatar)).Result;Assert.Equal(2,history.Count);
        Assert.All(history,v=>{Assert.Equal("Our World",v.OApp);Assert.Equal(place.PlaceId,v.PlaceId);Assert.Equal(DateTimeKind.Utc,v.VisitedUtc.Kind);});
        var karma=(await restarted.GetKarmaHistoryAsync(avatar)).Result;Assert.Equal(timed?0:2,karma.Count);Assert.All(karma,t=>Assert.Contains(place.Name,t.Description));

        // A restarted reader sees both arrivals exactly once, even after replays and departures.
        var boards=new CompetitionManager(provider.Object,dna,providers);
        foreach(var season in new[]{SeasonType.Daily,SeasonType.Weekly,SeasonType.Monthly,SeasonType.Quarterly,SeasonType.Yearly})
        {
            var rank=await boards.GetAvatarRankAsync(avatar,CompetitionType.Karma,season);
            if(timed) Assert.Equal(OASISResultErrorCodes.RecordNotFound,rank.ErrorCode);
            else
            {
                Assert.False(rank.IsError,rank.Message);
                Assert.Equal(150L,rank.Result.Score);
            }
        }

        if(timed)
        {
            // Simulate the persisted end of the attendance window, then exercise the
            // real venue confirmation twice against the same isolated provider.
            var store=new HolonManager(provider.Object,dna,providers);
            var settings=(await store.ReadAllSettingsAsync(avatar,"karma")).Result;
            var qualified=history.Single(v=>v.Id==firstId);
            qualified.VisitedUtc=DateTime.UtcNow.AddMinutes(-65);
            qualified.ActivityQualifiedUtc=DateTime.UtcNow.AddMinutes(-5);
            settings["placeVisits.v1"]=Newtonsoft.Json.JsonConvert.SerializeObject(history);
            Assert.True((await store.SaveSettingsAsync(avatar,"karma",settings)).Result);
            Assert.True((await restarted.ConfirmVenueAsync(avatar,firstId,place.PlaceId)).Result);
            Assert.True((await manager.ConfirmVenueAsync(avatar,firstId,place.PlaceId)).Result);
            Assert.Equal(100L,profile.Karma);
            var weekly=await boards.GetAvatarRankAsync(avatar,CompetitionType.Karma,SeasonType.Weekly);
            Assert.False(weekly.IsError,weekly.Message);
            Assert.Equal(100L,weekly.Result.Score);
        }

        var today=DateTime.UtcNow.Date;
        var lastWeek=today.AddDays(-(int)today.DayOfWeek).AddTicks(-1);
        var previous=await boards.UpdateScoreAtAsync(avatar,CompetitionType.Karma,SeasonType.Weekly,25,null,lastWeek);
        Assert.True(previous.Result,previous.Message);
        var current=await boards.GetAvatarRankAsync(avatar,CompetitionType.Karma,SeasonType.Weekly);
        Assert.Equal(timed?100L:150L,current.Result.Score);
        var priorSettings=await new HolonManager(provider.Object,dna,providers).ReadAllSettingsAsync(
            Guid.Empty,$"leaderboard:Karma:Weekly:{lastWeek.Date.AddDays(-6):yyyyMMdd}");
        var priorRows=Newtonsoft.Json.Linq.JArray.Parse(priorSettings.Result["entries"].ToString());
        Assert.Equal(25L,(long)Assert.Single(priorRows)["Score"]);

        var card=new KarmaManager.JournalCard("Park","Hedgehog");
        Assert.True((await restarted.JournalAsync(avatar,card)).IsError);
        var park=new PlaceVisitRecord{PlaceId="osm:node:124",Name="Test Park",Category="Park",Latitude=21,Longitude=-86};
        var visit=await restarted.ObservePlaceVisitAsync(avatar,park,true,Guid.NewGuid());
        Assert.False(visit.IsError,visit.Message);
        Assert.True((await restarted.JournalAsync(avatar,new("Park","Owl"))).IsError);
        long before=profile.Karma;
        var learned=await restarted.JournalAsync(avatar,card);
        Assert.False(learned.IsError,learned.Message);
        Assert.Equal(before+10,learned.Result.TotalKarma);
        Assert.Equal("Nature Friend",Assert.Single(learned.Result.Badges));
        var journalReplay=await manager.JournalAsync(avatar,card);
        Assert.False(journalReplay.IsError,journalReplay.Message);
        Assert.Equal("Park",Assert.Single(journalReplay.Result.Learned));
        Assert.Equal(before+10,journalReplay.Result.TotalKarma);
        Assert.Equal(before+10,profile.Karma);
        Assert.Single(profile.KarmaAkashicRecords.Where(x=>x.KarmaSourceDesc.Contains("[journal:")));
        Assert.Equal(2,KarmaManager.JournalBadges(3).Length);
        Assert.Equal(3,KarmaManager.JournalBadges(7).Length);
    }
}
