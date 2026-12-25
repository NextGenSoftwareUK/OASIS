using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MinIOOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS.UnitTests;

/// <summary>What the query surface refuses before it reaches a database.</summary>
[TestClass]
public class MinIOOASISQueryGuardTests
{

    [DataTestMethod]
    [DataRow(false, "CQL_SOURCE_UNAVAILABLE")]
    [DataRow(true, "CQL_QUERY_CANCELLED")]
    public async Task A_sandbox_source_that_cannot_be_reached_stays_inactive(bool cancelled, string code)
    {
        var provider = MinIOOASIS.ForOwnedSandboxQueries("password", Guid.NewGuid());
        using var cancel = new CancellationTokenSource();
        if (cancelled) cancel.Cancel();

        var result = await ((ICosmicReadOnlyQueryActivation)provider).ActivateQuerySourceAsync(cancel.Token);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(code, result.ErrorCode);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
