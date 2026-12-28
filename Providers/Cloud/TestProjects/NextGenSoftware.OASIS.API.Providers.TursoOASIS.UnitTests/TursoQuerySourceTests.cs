using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.TursoOASIS;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS.UnitTests;

/// <summary>The read-only query source: what it accepts, and what it does when it cannot reach its database.</summary>
[TestClass]
public class TursoQuerySourceTests
{
    private static string Catalogue() => $"{Guid.NewGuid():D},{Guid.NewGuid():D},{Guid.NewGuid():D}";

    [TestMethod]
    public void The_catalogue_must_be_three_distinct_ids()
    {
        var id = Guid.NewGuid().ToString("D");
        Assert.ThrowsException<ArgumentException>(() => TursoOASIS.ForOwnedSandboxQueries("token", $"{id},{id},{id}"));
        Assert.ThrowsException<ArgumentException>(() => TursoOASIS.ForOwnedSandboxQueries("token", id));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task A_source_that_cannot_be_reached_stays_inactive_and_refuses_queries(bool cancelled)
    {
        var provider = TursoOASIS.ForOwnedSandboxQueries("token", Catalogue());
        using var cancel = new CancellationTokenSource();
        if (cancelled) cancel.Cancel();

        var activated = await ((ICosmicReadOnlyQueryActivation)provider).ActivateQuerySourceAsync(cancel.Token);
        var queried = await provider.ExecuteCosmicQueryAsync<Holon>(null!);

        Assert.IsTrue(activated.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", queried.ErrorCode);
        Assert.AreEqual(Core.Enums.ProviderType.TursoOASIS, provider.QueryProviderType);
        Assert.IsNotNull(provider.QueryCapabilities);
    }
}
