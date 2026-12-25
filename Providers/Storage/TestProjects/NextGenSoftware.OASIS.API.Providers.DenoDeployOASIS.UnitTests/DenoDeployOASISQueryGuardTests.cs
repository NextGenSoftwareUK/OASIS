using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.UnitTests;

/// <summary>What the query surface refuses before it reaches a database.</summary>
[TestClass]
public class DenoDeployOASISQueryGuardTests
{
    [TestMethod]
    public async Task A_query_without_one_explicit_target_is_refused()
    {
        var provider = new DenoDeployOASIS("token", "database");

        var result = await provider.ExecuteCosmicQueryAsync<Holon>(null!);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
        Assert.IsNotNull(provider.QueryCapabilities);
        Assert.AreEqual(Core.Enums.ProviderType.DenoDeployOASIS, provider.QueryProviderType);
    }
}
