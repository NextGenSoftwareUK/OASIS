using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Conformance = NextGenSoftware.OASIS.Providers.ReplicaReceiverTests.ReplicaReceiverConformance;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.IntegrationTests;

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
        var provider = new NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS.DynamoDBOASIS(
            "fakeMyKeyId", "fakeSecretAccessKey", "us-east-1", Conformance.Setting("DYNAMODB_SERVICE_URL"));
        var activated = await provider.ActivateProviderAsync();
        if (activated.IsError || !activated.Result) throw new InvalidOperationException("Activation failed: " + activated.Message);
        try { await scenario(provider); }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
