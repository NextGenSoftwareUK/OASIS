using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OGEngine.Shared;
using Xunit;

public class RescueLootTests
{
    [Fact]
    public async Task CompassRetryRetainsBothReceiptIdsAndTheOriginalPiece()
    {
        var actor=Guid.NewGuid();
        var names=new[]{"Sun Needle","Moon Dial","Grove Lens"};
        for(int roll=0;roll<8;roll++)
        {
            var bytes=Guid.NewGuid().ToByteArray();
            bytes[0]=(byte)roll;
            var chest=new Guid(bytes);
            var receipts=new System.Collections.Generic.Dictionary<Guid,Guid>();
            for(int attempt=0;attempt<2;attempt++)
            {
                int calls=0;
                bool ok=await JourneyManager.DeliverChest(actor,chest,200,(owner,receipt,item)=>{
                    Assert.Equal(actor,owner);
                    Assert.NotEqual(Guid.Empty,receipt);
                    if(attempt==0) receipts.Add(receipt,item.Id);
                    else Assert.Equal(receipts[receipt],item.Id);
                    if(++calls==1) return Task.FromResult(true);
                    Assert.Equal(names[roll],item.Name);
                    Assert.Equal("QuestItem",item.ItemType.ToString());
                    return Task.FromResult(attempt==1);
                });
                Assert.Equal(roll>=3 || attempt==1,ok);
                Assert.Equal(roll<3?2:1,calls);
            }
        }
    }

    [Fact]
    public async Task RewardsMatchCharacterSheetIdsAndAttributes()
    {
        var actor=Guid.Parse(new string('a',32));
        Assert.True(await JourneyManager.DeliverLoot(actor,Guid.Parse(new string('b',32)),408,(a,op,item)=>{
            Assert.Equal(Guid.Parse("9934f435-4958-016c-28bb-61f28705ebd3"),item.Id);
            Assert.Equal("Ring",item.Properties["equipmentSlot"]);
            Assert.Equal(10,item.Properties["Attack"]);
            Assert.Equal(5,item.Properties["Magic"]);
            return Task.FromResult(true);
        }));
        Assert.True(await JourneyManager.DeliverPurchase(actor,5,(a,op,item)=>{
            Assert.Equal(Guid.Parse("53fe204f-1320-70c4-6e9b-5e27c4aa166c"),item.Id);
            Assert.Equal("Amulet",item.Properties["equipmentSlot"]);
            Assert.Equal(1,item.Properties["Mana"]);
            return Task.FromResult(true);
        }));
        Assert.True(await JourneyManager.DeliverGear(actor,2,(a,op,item)=>{
            Assert.Equal(Guid.Parse("f0c78d56-0556-47e1-ec70-032bd47b9664"),item.Id);
            Assert.Equal("Helm",item.Properties["equipmentSlot"]);
            Assert.Equal(4,item.Properties["Defence"]);
            return Task.FromResult(true);
        }));
    }

    [Fact]
    public void EveryRollHasAValidTierAndBossOddsAreBetter()
    {
        var normal=new int[5];
        var boss=new int[5];
        for(int n=0;n<1000;n++)
        {
            int a=JourneyManager.LootRoll(false,n,n%10);
            int b=JourneyManager.LootRoll(true,n,n%10);
            Assert.True(WorldJourney.ValidLoot(a) && WorldJourney.ValidLoot(b));
            Assert.True(b>=a);
            normal[a/100]++;
            boss[b/100]++;
        }
        Assert.Equal(new[]{650,250,80,18,2},normal);
        Assert.Equal(new[]{0,600,280,100,20},boss);
        Assert.Throws<ArgumentOutOfRangeException>(()=>JourneyManager.LootRoll(true,1000,1));
    }

    [Fact]
    public void ClaimCannotSubstituteAnotherItemOrRepeat()
    {
        var state=new WorldJourney();
        var key=Guid.NewGuid();
        var id=Guid.NewGuid();
        var move="loot1/"+key.ToString("N");
        Assert.False(state.Apply(move,0,id));
        state.RescueLoot.Add(key,408);
        Assert.False(state.Apply(move+"/0",0,id));
        Assert.False(state.Apply("loot1/"+Guid.NewGuid().ToString("N"),0,id));
        Assert.True(state.Apply(move,0,id));
        Assert.True(state.Apply(move,0,id));
        Assert.Empty(state.RescueLoot);
        Assert.False(state.Apply(move,1,Guid.NewGuid()));
        state.RescueLoot.Add(key,410);
        Assert.False(state.Valid());
        Assert.False(state.Apply(move,1,Guid.NewGuid()));
    }

    [Fact]
    public async Task RetriesUseTheSameItemAndReceipt()
    {
        var actor=Guid.NewGuid();
        for(int piece=0;piece<10;piece++)
        {
            var key=Guid.NewGuid();
            Guid op=Guid.Empty,itemId=Guid.Empty;
            for(int attempt=0;attempt<2;attempt++)
            {
                Assert.Equal(attempt==1,await JourneyManager.DeliverLoot(actor,key,400+piece,(owner,receipt,item)=>{
                    Assert.Equal(actor,owner);
                    Assert.NotEqual(Guid.Empty,receipt);
                    Assert.NotEqual(Guid.Empty,item.Id);
                    Assert.Equal(WorldJourney.LootNames[piece],item.Name);
                    Assert.Equal("Mythical",item.Rarity);
                    Assert.Equal(piece==0?"Weapon":piece==1?"Shield":piece>=8?"Accessory":"Armour",item.ItemType.ToString());
                    Assert.False(item.Stack);
                    if(attempt==0){op=receipt;itemId=item.Id;}
                    Assert.Equal(op,receipt);
                    Assert.Equal(itemId,item.Id);
                    return Task.FromResult(attempt==1);
                }));
            }
        }
        Assert.False(await JourneyManager.DeliverLoot(actor,Guid.NewGuid(),500,null));
    }
}
