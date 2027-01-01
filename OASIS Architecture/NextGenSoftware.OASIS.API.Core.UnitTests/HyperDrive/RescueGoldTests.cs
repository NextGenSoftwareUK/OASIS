using System;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;
using NextGenSoftware.OGEngine.Shared;

public class RescueGoldTests
{
    [Fact]
    public void RescueGoldIsPersonalButOtherGamesCanTradeGold()
    {
        var record=new NextGenSoftware.OASIS.API.Core.Objects.InventoryItem {
            Id=Guid.NewGuid(), Name="Rescue Gold", GameSource="Our World", Quantity=10,
            ItemType=NextGenSoftware.OASIS.API.Core.Enums.InventoryItemType.Gold };
        var bag=new NextGenSoftware.OASIS.API.Core.Interfaces.IInventoryItem[]{record};
        Assert.False(AvatarManager.PlanAvatarTransfer(bag,record.Name,record.Id,1,out _,out _));
        Assert.False(AvatarManager.PlanAvatarTransfer(bag,record.Name,null,10,out _,out _));
        Assert.Equal(10,record.Quantity);
        record.GameSource="Another game";
        Assert.True(AvatarManager.PlanAvatarTransfer(bag,record.Name,record.Id,10,out _,out _));
    }

    static WorldJourney Village()
    {
        var state=new WorldJourney {WorkshopSite=Guid.NewGuid(),RescueBalance=10};
        state.Workshop[7]=1;
        return state;
    }

    [Theory]
    [InlineData("shop1/wood",0,4,5)]
    [InlineData("shop1/fibre",2,4,5)]
    [InlineData("shop1/ore",3,2,0)]
    public void MarketSavesGoldAndGoodsOnce(string action,int slot,int count,int left)
    {
        var state=Village();
        var id=Guid.NewGuid();
        Assert.True(state.Apply(action,0,id));
        Assert.True(state.Apply(action,0,id));
        Assert.False(state.Apply(action,0,Guid.NewGuid()));
        Assert.False(state.Apply("shop1/other",0,id));
        Assert.Equal(count,state.Workshop[slot]);
        Assert.Equal(left,state.RescueBalance);
        Assert.True(state.Valid());
    }

    [Fact]
    public void MarketFailsClosed()
    {
        var state=Village();
        bool Try(string action="shop1/wood")=>state.Apply(action,0,Guid.NewGuid());
        Assert.False(Try("victory"));
        Assert.False(Try("shop1/wood/0"));
        Assert.False(Try("shop2/wood"));
        state.Workshop[0]=96;
        Assert.False(Try());
        state.Workshop[0]=95;
        state.VillageDamage[24]=state.MaxHp(24);
        Assert.False(Try());
        state.VillageDamage[24]=0;
        state.ShopAvailable=false;
        Assert.False(Try());
        state.ShopAvailable=true;
        state.WorkshopSite=Guid.Empty;
        Assert.False(Try());
        state.WorkshopSite=Guid.NewGuid();
        Assert.Equal(10,state.RescueBalance);
        state.RescueBalance=4;
        Assert.False(Try());
        Assert.Equal(4,state.RescueBalance);
        state.RescueBalance=5;
        Assert.True(Try());
        Assert.Equal(99,state.Workshop[0]);
        Assert.Equal(0,state.RescueBalance);
    }

    [Fact]
    public void SmithRequiresPaymentBeforeDeliveryAndKeepsPaidOrders()
    {
        var state=Village();
        state.Chapter=2;
        state.RescueBalance=165;
        int revision=0;
        foreach(var item in WorldJourney.Smith)
        {
            string buy="shopGear1/"+item.key,claim="claimGear1/"+item.key;
            Assert.False(state.Apply(claim,revision,Guid.NewGuid()));
            var id=Guid.NewGuid();
            Assert.True(state.Apply(buy,revision,id));
            Assert.True(state.Apply(buy,revision++,id));
            Assert.False(state.Apply(buy,revision,Guid.NewGuid()));
            state.VillageDamage[24]=state.MaxHp(24);
            id=Guid.NewGuid();
            Assert.True(state.Apply(claim,revision,id));
            Assert.True(state.Apply(claim,revision++,id));
            Assert.False(state.Apply(claim,revision,Guid.NewGuid()));
            state.VillageDamage[24]=0;
        }
        Assert.Equal(0,state.RescueBalance);
        Assert.Equal(1023,state.PaidGear);
        Assert.Equal(1023,state.ClaimedGear);
        var pieces=new System.Collections.Generic.HashSet<int>();
        foreach(var item in WorldJourney.Smith)
            Assert.True(pieces.Add(WorldJourney.SmithPiece(item.key)));
        Assert.Equal(WorldJourney.LootNames.Length,pieces.Count);
        Assert.True(state.Valid());
    }

    [Fact]
    public void SmithRejectsUnpaidOrLockedGear()
    {
        var state=Village();
        Assert.False(state.Apply("shopGear1/blade",0,Guid.NewGuid()));
        state.RescueBalance=100;
        Assert.False(state.Apply("shopGear1/amulet",0,Guid.NewGuid()));
        Assert.False(state.Apply("shopGear1/blade/0",0,Guid.NewGuid()));
        state.WorkshopSite=Guid.Empty;
        Assert.False(state.Apply("shopGear1/shield",0,Guid.NewGuid()));
        Assert.Equal(100,state.RescueBalance);
        state.ClaimedGear=1;
        Assert.False(state.Valid());
    }

    [Theory]
    [InlineData("health",0)]
    [InlineData("mana",1)]
    [InlineData("stamina",2)]
    public void PotionIsPaidOnceAndCanBeUsedAwayFromHome(string key,int slot)
    {
        var state=Village();
        var id=Guid.NewGuid();
        string buy="shopPotion1/"+key,drink="drink1/"+key;
        Assert.False(state.Apply(drink,0,id));
        Assert.True(state.Apply(buy,0,id));
        Assert.True(state.Apply(buy,0,id));
        Assert.Equal(5,state.RescueBalance);
        Assert.Equal(1,state.Potions[slot]);
        state.WorkshopSite=Guid.Empty;
        state.Workshop[7]=0;
        Assert.False(state.Apply(buy,1,Guid.NewGuid()));
        var use=Guid.NewGuid();
        Assert.True(state.Apply(drink,1,use));
        Assert.True(state.Apply(drink,1,use));
        Assert.False(state.Apply(drink,2,Guid.NewGuid()));
        Assert.Equal(0,state.LastPicnicDay);
        Assert.Equal(0,state.LastPulseDay);
        Assert.Equal(new int[3],state.Potions);
        Assert.True(state.Valid());
    }

    [Fact]
    public void PotionLimitAndPriceAreEnforced()
    {
        var state=Village();
        state.Potions[0]=9;
        Assert.False(state.Apply("shopPotion1/health",0,Guid.NewGuid()));
        Assert.False(state.Apply("shopPotion1/karma",0,Guid.NewGuid()));
        Assert.False(state.Apply("drink1/health/500",0,Guid.NewGuid()));
        Assert.Equal(10,state.RescueBalance);
        state.RescueBalance=4;
        Assert.False(state.Apply("shopPotion1/mana",0,Guid.NewGuid()));
        state.Potions[0]=10;
        Assert.False(state.Valid());
        state.Potions=new int[1];
        Assert.False(state.Valid());
    }

    [Theory]
    [InlineData("Pollution Titan","Poison")]
    [InlineData("Moss Giant","Poison")]
    [InlineData("Rogue Robot","Lightning")]
    [InlineData("Star Invader","Lightning")]
    [InlineData("Lost Dragon","Fire")]
    [InlineData("Shadow Wisp","Shadow")]
    [InlineData("Shadow Titan","Shadow")]
    [InlineData("Sleepy Zombie","Cold")]
    public void WardProtectsMatchingTeamOnly(string rival,string element)
    {
        var party=new[]{"",element,element};
        Assert.Equal(4,WorldJourney.Resistance("Rescue",rival,party));
        Assert.Equal(0,WorldJourney.Resistance("Duel",rival,party));
        Assert.Equal(0,WorldJourney.Resistance("Practice",rival,party));
        Assert.Equal(0,WorldJourney.Resistance("Rescue","Unknown",party));
        Assert.Equal(element=="Shadow"?4:0,WorldJourney.Resistance("Restore","Shadow Titan",party));
    }

    [Fact]
    public void WardOnlyConsumesOneBottleWithNoActiveBuff()
    {
        var state=Village();
        state.RescueBalance=20;
        Assert.False(state.Apply("ward1/Fire",0,Guid.NewGuid()));
        Assert.False(state.Apply("shopWard1/Unknown",0,Guid.NewGuid()));
        Assert.True(state.Apply("shopWard1/Fire",0,Guid.NewGuid()));
        Assert.True(state.Apply("shopWard1/Cold",1,Guid.NewGuid()));
        Assert.Equal(0,state.RescueBalance);
        Assert.False(state.Apply("shopWard1/Shadow",2,Guid.NewGuid()));
        var id=Guid.NewGuid();
        Assert.True(state.Apply("ward1/Fire",2,id));
        var until=state.WardUntilUtc;
        Assert.True(state.Apply("ward1/Fire",2,id));
        Assert.Equal(until,state.WardUntilUtc);
        Assert.Equal("Fire",state.CurrentWard(until.AddSeconds(-1)));
        Assert.Equal("",state.CurrentWard(until));
        Assert.False(state.Apply("ward1/Cold",3,Guid.NewGuid()));
        Assert.Equal(1,state.Resistances[1]);
        state.WardUntilUtc=DateTime.UtcNow.AddSeconds(-1);
        Assert.True(state.Apply("ward1/Cold",3,Guid.NewGuid()));
        Assert.Equal(0,state.Resistances[1]);
        Assert.Equal("Cold",state.CurrentWard(DateTime.UtcNow));
    }

    readonly Guid hero=Guid.NewGuid(),friend=Guid.NewGuid(),session=Guid.NewGuid();

    [Theory]
    [InlineData("Practice",false,0)]
    [InlineData("Duel",true,0)]
    [InlineData("Restore",false,0)]
    [InlineData("Restore",true,25)]
    [InlineData("Rescue",false,10)]
    public void AwardsOnlyCooperativeVictories(string mode,bool restored,int expected)
    {
        var drop=RescueGold.ForVictory(hero,session,mode,true,false,10,0,new[]{hero,friend},restored);
        Assert.Equal(expected,drop.coins);
        Assert.Equal(expected==0,drop.receipt==Guid.Empty);
    }

    [Fact]
    public void EachParticipantHasOneStableReceiptPerRescue()
    {
        Guid Key(Guid actor,Guid match,params Guid[] team)=>
            RescueGold.ForVictory(actor,match,"Rescue",true,false,1,0,team,false).receipt;
        var first=Key(hero,session,hero,friend);
        Assert.NotEqual(Guid.Empty,first);
        Assert.Equal(first,Key(hero,session,friend,hero));
        Assert.NotEqual(first,Key(friend,session,hero,friend));
        Assert.NotEqual(first,Key(hero,Guid.NewGuid(),hero,friend));
        Assert.Equal(Guid.Empty,Key(hero,session,friend,Guid.NewGuid()));
        Assert.Equal(Guid.Empty,Key(hero,session,hero,hero));
        Assert.Equal(Guid.Empty,Key(hero,session));
    }

    [Fact]
    public void AGuardianCanBeRescuedAloneButTitansStillRequireATeam()
    {
        (Guid receipt,int coins) Solo(string mode,bool restored=false)=>
            RescueGold.ForVictory(hero,session,mode,true,false,1,0,new[]{hero},restored);
        var drop=Solo("Rescue");
        Assert.Equal(10,drop.coins);
        Assert.NotEqual(Guid.Empty,drop.receipt);
        Assert.Equal(drop,Solo("Rescue"));
        Assert.Equal((Guid.Empty,0),Solo("Practice"));
        Assert.Equal((Guid.Empty,0),Solo("Duel"));
        Assert.Equal((Guid.Empty,0),Solo("Restore",true));
    }

    [Theory]
    [InlineData(false,false,10,0)]
    [InlineData(true,true,10,0)]
    [InlineData(true,false,0,0)]
    [InlineData(true,false,10,1)]
    public void RejectsUnfinishedAbandonedAndLostRescues(bool finished,bool left,int energy,int target)
    {
        Assert.Equal(0,RescueGold.ForVictory(hero,session,"Rescue",finished,left,energy,target,new[]{hero,friend},false).coins);
    }
}
