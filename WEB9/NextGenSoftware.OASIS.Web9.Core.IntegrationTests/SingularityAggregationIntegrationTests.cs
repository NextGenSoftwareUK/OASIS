using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web9.Core.Managers;

namespace NextGenSoftware.OASIS.Web9.Core.IntegrationTests;

/// <summary>Real HTTP probes: layers that are not listening must be reported unreachable with an error, never healthy.</summary>
[TestClass]
public class SingularityAggregationIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Layers_on_closed_ports_are_reported_unreachable()
    {
        var manager = new SingularityAggregationManager
        {
            LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = "http://127.0.0.1:1", ["WEB5"] = "http://127.0.0.1:2" }
        };
        var report = await manager.GetUnifiedStatusAsync();
        Assert.AreEqual(2, report.TotalLayerCount);
        Assert.AreEqual(0, report.HealthyLayerCount);
        Assert.IsFalse(report.AllLayersHealthy);
        Assert.IsTrue(report.Layers.All(l => !l.IsReachable && !string.IsNullOrEmpty(l.Error)));
    }
}
