using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;
using Xunit;

public class VillageRaidClockTests
{
    [Fact]
    public async Task VisitingWithoutSpendingSettlesEachNewWaveOnce()
    {
        var now=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
        var receipt=Guid.NewGuid();
        var state=new WorldJourney{WorkshopSite=Guid.NewGuid(),Revision=4,LastOperation=receipt,LastAction="gather/grove"};
        state.Workshop[7]=1;
        state.Fortifications[0]=1;
        int writes=0;
        string payload=null;
        Task<bool> Save(string json,string history)
        {
            writes++;
            payload=json;
            Assert.NotEmpty(JsonConvert.DeserializeObject<SortedDictionary<int,int>>(history));
            return Task.FromResult(true);
        }
        foreach(var date in new[]{now,now.AddDays(9),now.AddDays(10)})
        {
            int prior=state.LastRaid;
            var changes=JourneyManager.GuardHistory(null,state,date);
            Assert.True(await JourneyManager.SaveRaidClock(state,prior,changes,Save));
            state=JsonConvert.DeserializeObject<WorldJourney>(payload);
            Assert.Equal(WorldJourney.RaidWindow(state.WorkshopSite,date),state.LastRaid);
            Assert.Equal(receipt,state.LastOperation);
            Assert.Equal(4,state.Revision);
            if(prior>0) Assert.Equal(2,state.RaidReport.Split('\n').Length);
            Assert.True(await JourneyManager.SaveRaidClock(state,state.LastRaid,changes,Save));
        }
        Assert.Equal(3,writes);
        Assert.False(await JourneyManager.SaveRaidClock(state,state.LastRaid-1,new SortedDictionary<int,int>(),
            (_,__)=>Task.FromResult(false)));
    }
}
