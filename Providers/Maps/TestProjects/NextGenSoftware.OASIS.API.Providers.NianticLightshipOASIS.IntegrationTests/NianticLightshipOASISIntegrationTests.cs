using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NianticLightshipOASIS.IntegrationTests;

/// <summary>Niantic sunset the Lightship Maps endpoints in October 2025, so the provider must report that honestly instead of
/// claiming success. These tests exercise the real provider and assert that behaviour.</summary>
[TestClass]
public class NianticLightshipOASISIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public void DrawRouteOnMap_reports_the_sunset_instead_of_success()
    {
        var provider = new NianticLightshipOASIS();
        Assert.IsFalse(provider.DrawRouteOnMap(0f, 0f, 1f, 1f));
        Assert.AreEqual(NianticLightshipOASIS.UnavailableReason, provider.LastError);
    }
}
