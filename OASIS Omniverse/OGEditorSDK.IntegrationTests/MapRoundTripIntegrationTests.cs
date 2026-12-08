using Microsoft.VisualStudio.TestTools.UnitTesting;
using OGEditorSDK.TestHarness;

namespace OGEditorSDK.IntegrationTests;

[TestClass]
public class MapRoundTripIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public void Quake_map_converts_to_Quake3_on_disk() => MapRoundTrip.Run();
}
