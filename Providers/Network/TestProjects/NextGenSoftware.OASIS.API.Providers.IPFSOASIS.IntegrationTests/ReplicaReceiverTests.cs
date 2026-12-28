using Xunit;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.DNA;
using Conformance = NextGenSoftware.OASIS.Providers.ReplicaReceiverTests.ReplicaReceiverConformance;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS.IntegrationTests;

public class ReplicaReceiverTests
{
    [Fact]
    public Task NewRecordIsCopied() => Run(Conformance.NewRecordIsCopied);

    [Fact]
    public Task UnseenLaterVersionIsRefused() => Run(Conformance.UnseenLaterVersionIsRefused);

    [Fact]
    public Task RefusedRecordDoesNotBlockUnrelatedRecord() => Run(Conformance.RefusedRecordDoesNotBlockUnrelatedRecord);

    [Fact]
    public Task HardDeleteOfUnseenRecordIsRefused() => Run(Conformance.HardDeleteOfUnseenRecordIsRefused);

    [Fact]
    public Task SameDeliveryTwiceChangesNothing() => Run(Conformance.SameDeliveryTwiceChangesNothing);

    private static async Task Run(Func<IOASISStorageProvider, Task> scenario)
    {
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings
        {
            IPFSOASIS = new IPFSOASISSettings { ConnectionString = Conformance.Setting("IPFSOASIS_TEST_API") }
        };
        Conformance.Setting("OASIS_IPFS_STORAGE_ENCRYPTION_KEY");
        var directory = Directory.CreateTempSubdirectory("oasis-ipfs-replica-");
        var provider = new NextGenSoftware.OASIS.API.Providers.IPFSOASIS.IPFSOASIS(dna, Path.Combine(directory.FullName, "dna.json"));
        try
        {
            var activated = await provider.ActivateProviderAsync();
            Assert.True(activated.Result && !activated.IsError, activated.Message);
            // The catalogue publishes its storage identity with its first write; a replica needs that identity.
            var seed = await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "catalogue seed" }, saveChildren: false);
            Assert.True(seed.IsSaved && !seed.IsError, seed.Message);
            await scenario(provider);
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            directory.Delete(recursive: true);
        }
    }
}
