using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web10.Core.Managers;
using NextGenSoftware.OASIS.Web9.Core.Managers;

namespace NextGenSoftware.OASIS.Web10.Core.IntegrationTests;

/// <summary>The WEB10 -> WEB9 -> HTTP path against closed ports: versions come from the boot loader and the unified status is honest.</summary>
[TestClass]
public class SourceManagerIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Source_report_carries_versions_and_an_unhealthy_status_when_layers_are_down()
    {
        var aggregation = new SingularityAggregationManager
        {
            LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = "http://127.0.0.1:1" }
        };
        var report = await new SourceManager(aggregation).GetSourceAsync();
        Assert.IsFalse(string.IsNullOrWhiteSpace(report.OasisRuntimeVersion));
        Assert.IsFalse(string.IsNullOrWhiteSpace(report.OasisApiVersion));
        Assert.IsFalse(report.UnifiedStatus.AllLayersHealthy);
        Assert.AreEqual(1, report.UnifiedStatus.TotalLayerCount);
    }
}
