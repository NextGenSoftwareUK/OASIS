using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Layers.HostTests;

namespace NextGenSoftware.OASIS.Web7.WebAPI.IntegrationTests;

[TestClass]
public class Web7HostIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task The_host_boots_serves_health_and_swagger_and_requires_the_api_key()
    {
        var outcome = await LayerHost.RunAsync("NextGenSoftware.OASIS.Web7.WebAPI", "/v1/collective-consciousness/spaces/x/field");
        Assert.AreEqual(HttpStatusCode.OK, outcome.Health);
        Assert.IsTrue(outcome.SecurityHeaders);
        StringAssert.Contains(outcome.Swagger, "/v1/symbiosis/sessions");
        Assert.AreEqual(HttpStatusCode.Unauthorized, outcome.WithoutKey);
    }
}
