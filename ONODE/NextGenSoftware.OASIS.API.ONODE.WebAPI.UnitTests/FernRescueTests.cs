using Xunit;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

public class FernRescueTests
{
    [Theory]
    [InlineData("Park",50,"park",false,true)]
    [InlineData("Park",50.1,"park",false,false)]
    [InlineData("Forest",12,"elsewhere",false,false)]
    [InlineData("Forest",12,null,false,false)]
    [InlineData("Yoga",4,"park",false,false)]
    [InlineData("Park",5,"park",true,false)]
    [InlineData("Park",double.NaN,"park",false,false)]
    public void RescueRequiresAnActiveNearbyNatureVisit(string category,double distance,string active,bool warming,bool expected)
    {
        var observation=new PlaceObservation { PlaceId="park", RescueStegosaurus=true, WarmEggs=warming };
        var visit=active==null ? null : new PlaceVisitRecord { PlaceId=active };
        var place=new WorldscapePlace { Id="park", Category=category };
        Assert.Equal(expected,PlaceVisitService.CanRescue(observation,visit,place,distance));
    }
}
