using System.Linq;
using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>A route that returns somebody's whole avatar from a public chain identifier is for Wizards only.</summary>
public class AvatarByChainKeyRouteTests
{
    [Theory]
    [InlineData(typeof(EOSIOController), "GetAvatarForEOSIOAccountName")]
    [InlineData(typeof(HolochainController), "GetAvatarForHolochainAgentId")]
    public void TheRouteNeedsAWizard(System.Type controller, string action)
    {
        var attribute = controller.GetMethod(action)!.GetCustomAttributes()
            .OfType<global::AuthorizeAttribute>().Single();
        var types = (System.Collections.Generic.IEnumerable<AvatarType>)typeof(global::AuthorizeAttribute)
            .GetField("_avatarTypes", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(attribute)!;

        Assert.Equal(AvatarType.Wizard, Assert.Single(types));
    }
}
