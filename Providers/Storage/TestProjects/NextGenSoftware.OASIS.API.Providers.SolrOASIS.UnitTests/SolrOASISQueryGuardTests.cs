using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SolrOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SolrOASIS.UnitTests;

/// <summary>What the query surface refuses before it reaches a database.</summary>
[TestClass]
public class SolrOASISQueryGuardTests
{
    [TestMethod]
    public async Task A_query_without_one_explicit_target_is_refused()
    {
        var provider = new SolrOASIS("http://127.0.0.1:1");

        var result = await provider.ExecuteCosmicQueryAsync<Holon>(null!);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
        Assert.IsNotNull(provider.QueryCapabilities);
        Assert.AreEqual(Core.Enums.ProviderType.SolrOASIS, provider.QueryProviderType);
    }

    [DataTestMethod]
    [DataRow(false, "CQL_SOURCE_UNAVAILABLE")]
    [DataRow(true, "CQL_QUERY_CANCELLED")]
    public async Task A_sandbox_source_that_cannot_be_reached_stays_inactive(bool cancelled, string code)
    {
        var provider = SolrOASIS.ForOwnedSandboxQueries("key", Guid.NewGuid());
        using var cancel = new CancellationTokenSource();
        if (cancelled) cancel.Cancel();

        var result = await ((ICosmicReadOnlyQueryActivation)provider).ActivateQuerySourceAsync(cancel.Token);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(code, result.ErrorCode);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
