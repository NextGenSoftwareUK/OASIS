using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Conformance = NextGenSoftware.OASIS.Providers.ReplicaReceiverTests.ReplicaReceiverConformance;

namespace NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS.IntegrationTests;

[TestClass]
public class ReplicaReceiverTests
{
    [TestMethod]
    public Task NewRecordIsCopied() => Run(Conformance.NewRecordIsCopied);

    [TestMethod]
    public Task UnseenLaterVersionIsRefused() => Run(Conformance.UnseenLaterVersionIsRefused);

    [TestMethod]
    public Task RefusedRecordDoesNotBlockUnrelatedRecord() => Run(Conformance.RefusedRecordDoesNotBlockUnrelatedRecord);

    [TestMethod]
    public Task HardDeleteOfUnseenRecordIsRefused() => Run(Conformance.HardDeleteOfUnseenRecordIsRefused);

    [TestMethod]
    public Task SameDeliveryTwiceChangesNothing() => Run(Conformance.SameDeliveryTwiceChangesNothing);

    private static async Task Run(Func<IOASISStorageProvider, Task> scenario)
    {
        var provider = new NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS.SQLServerDBOASIS(
            Conformance.Setting("OASIS_REPLICA_SQLSERVER_CONNECTION"));
        var activated = await provider.ActivateProviderAsync();
        if (activated.IsError || !activated.Result) throw new InvalidOperationException("Activation failed: " + activated.Message);
        try
        {
            // A replica destination needs the persisted routing identity that enrolment captures.
            var identity = await provider.CaptureStorageIdentityAsync();
            if (identity.IsError || identity.Result == null) throw new InvalidOperationException("Storage identity failed: " + identity.Message);
            await scenario(provider);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
