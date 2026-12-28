using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS.UnitTests;

[TestClass]
public sealed class ZeroDevCqlTests
{
    [TestMethod]
    public async Task CqlWithoutConfigureEvmReportsSourceUnavailable()
    {
        var provider = new ZeroDevOASIS();
        Assert.AreEqual(CosmicQueryFeatures.None, provider.QueryCapabilities.Features);

        var result = await provider.ExecuteCosmicQueryAsync<Holon>(null!);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", result.ErrorCode);
    }
}
