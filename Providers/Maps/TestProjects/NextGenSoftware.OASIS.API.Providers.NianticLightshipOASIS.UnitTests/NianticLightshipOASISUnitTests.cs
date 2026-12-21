using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NianticLightshipOASIS.UnitTests;

[TestClass]
public class NianticLightshipOASISUnitTests
{
    [TestMethod]
    public void Unavailable_calls_return_false_and_record_the_reason()
    {
        var provider = new NianticLightshipOASIS();
        Assert.IsFalse(provider.DrawRouteOnMap(0f, 0f, 1f, 1f));
        Assert.AreEqual(NianticLightshipOASIS.UnavailableReason, provider.LastError);
    }

    [TestMethod]
    public void UnavailableReason_names_the_sunset()
        => StringAssert.Contains(NianticLightshipOASIS.UnavailableReason, "sunset");
}
