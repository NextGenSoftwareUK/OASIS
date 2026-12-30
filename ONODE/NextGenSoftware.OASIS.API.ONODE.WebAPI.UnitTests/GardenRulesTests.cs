using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Gardens;
using Xunit;

public sealed class GardenRulesTests
{
    [Fact]
    public void ReconnectingAcrossMidnightRequiresANewObservation()
    {
        var reset=new DateTime(2027,1,1,0,0,0,DateTimeKind.Utc);
        var yesterday=reset.AddTicks(-1);
        Assert.False(GardenRules.NewRefill(yesterday,0,reset));
        Assert.True(GardenRules.NewRefill(reset,yesterday.Ticks,reset));
        Assert.False(GardenRules.NewRefill(reset,reset.Ticks,reset.AddSeconds(1)));
    }

    [Fact]
    public void RefillReplayCannotRestoreSpentWater()
    {
        var now=new DateTime(2027,1,2,0,1,0,DateTimeKind.Utc);
        var fix=now.AddSeconds(-5).AddTicks(17);
        Assert.True(GardenRules.NewRefill(fix,0,now));
        Assert.False(GardenRules.NewRefill(fix,fix.Ticks,now));
        Assert.False(GardenRules.NewRefill(fix,now.Ticks,now));
        Assert.True(GardenRules.NewRefill(now,fix.Ticks,now));
        Assert.False(GardenRules.NewRefill(now.AddSeconds(-61),0,now));
        Assert.Throws<ArgumentException>(()=>GardenRules.NewRefill(now.AddMinutes(-3),0,now));
    }

    [Theory]
    [InlineData("Park",true)]
    [InlineData("Forest",true)]
    [InlineData("Woodland",true)]
    [InlineData("Stream",false)]
    [InlineData("River",false)]
    [InlineData("Farm",false)]
    public void PlantSearchAndWriteShareTheNatureAreaList(string category,bool allowed)
        => Assert.Equal(allowed,GardenRules.CanPlantAt(category));

    [Fact]
    public void GardenChecksOwnerFollowingAndExpeditionBeforeGivingBonus()
    {
        var actor=System.Guid.NewGuid();
        var pet=new Pet {Element="Water",IsActive=true,Progress=new PetProgress()};
        var egg=new Egg {AvatarId=actor,Nest=new PetNest(),IsHatched=true,HatchedPets=new(){pet}};
        string Element()=>GardenRules.FollowingElement(actor,new[]{egg});
        Assert.Equal("Water",Element());
        pet.Progress.ReturnUtc=System.DateTime.UtcNow.AddHours(-1);
        Assert.Empty(Element());
        pet.Progress.ReturnUtc=null;
        pet.IsActive=false;
        Assert.Empty(Element());
        pet.IsActive=true;
        egg.IsHatched=false;
        Assert.Empty(Element());
        egg.IsHatched=true;
        egg.AvatarId=System.Guid.NewGuid();
        Assert.Empty(Element());
    }

    [Theory]
    [InlineData("Water",6,30)]
    [InlineData("Nature",5,24)]
    [InlineData("Fire",5,30)]
    [InlineData("",5,30)]
    public void CompanionChangesOnlyItsOwnGardeningAction(string element,int water,int days)
    {
        var tree=new SeedSpecies {GrowthDays=30,CareRequired=40};
        Assert.Equal(water,GardenRules.RefillAmount(element));
        Assert.Equal(days,GardenRules.PlantGrowthDays(tree,element));
        Assert.Equal(30,tree.GrowthDays);
        Assert.Equal(1,GardenRules.PlantGrowthDays(new SeedSpecies {GrowthDays=1},element));
    }
    [Fact] public void GrowthNeedsBothTimeAndCareAndNeverExceedsMaturity()
    {
        var flower=GardenRules.Get("wildflower");var planted=DateTime.UtcNow.AddDays(-30);
        Assert.Equal(0,GardenRules.Progress(flower,planted,DateTime.UtcNow,0,0));
        Assert.Equal(.5,GardenRules.Progress(flower,planted,DateTime.UtcNow,3,2));
        Assert.Equal(1,GardenRules.Progress(flower,planted,DateTime.UtcNow,20,20));
        Assert.Equal("Alive",GardenRules.Stage(1));
        Assert.Equal(0,GardenRules.Progress(flower,DateTime.UtcNow.AddDays(1),DateTime.UtcNow,20,20));
    }
    [Theory] [InlineData("claim")] [InlineData("Water")] [InlineData(null)]
    public void UnknownActionsCannotRequestRewards(string action)=>Assert.Throws<ArgumentException>(()=>GardenRules.ValidateAction(action));
    [Fact] public void LocationMustBeFreshAndUtc()
    {
        var now=DateTime.UtcNow;GardenRules.ValidateObservation(now,now);
        Assert.Throws<ArgumentException>(()=>GardenRules.ValidateObservation(now.AddMinutes(-3),now));
        Assert.Throws<ArgumentException>(()=>GardenRules.ValidateObservation(DateTime.SpecifyKind(now,DateTimeKind.Unspecified),now));
    }
}
