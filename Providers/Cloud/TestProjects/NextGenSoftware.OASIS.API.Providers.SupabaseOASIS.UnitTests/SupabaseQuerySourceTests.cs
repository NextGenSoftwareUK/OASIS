using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.SupabaseOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS.UnitTests;

/// <summary>The public query source: what it requires, and what it does when it cannot reach its database.</summary>
[TestClass]
public class SupabaseQuerySourceTests
{
    [TestMethod]
    public void A_public_source_needs_a_probe_record()
    {
        using var client = new HttpClient();
        Assert.ThrowsException<ArgumentException>(() =>
            SupabaseOASIS.CreatePublicQueryProvider("http://127.0.0.1:1", "gateway", "reader", client, Guid.Empty));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task A_source_that_cannot_be_reached_stays_inactive_and_refuses_queries(bool cancelled)
    {
        using var client = new HttpClient();
        var provider = SupabaseOASIS.CreatePublicQueryProvider("http://127.0.0.1:1", "gateway", "reader", client, Guid.NewGuid());
        using var cancel = new CancellationTokenSource();
        if (cancelled) cancel.Cancel();

        var activated = await provider.ActivateQuerySourceAsync(cancel.Token);
        var queried = await provider.ExecuteCosmicQueryAsync<Holon>(null!);

        Assert.IsTrue(activated.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", queried.ErrorCode);
        Assert.IsNotNull(provider.QueryCapabilities);
    }
}
