using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

// The monthly mint limit against a real, throwaway MongoDB replica set. Never the shared Atlas cluster.
[TestClass]
public class MongoMintLastSlotTests
{
    [TestMethod]
    [DoNotParallelize]
    public async Task OnlyOneOfTwoRequestsAtOnceGetsTheLastSlot()
    {
        var connection = Environment.GetEnvironmentVariable("OASIS_MONGO_CONFORMANCE_URI")
            ?? throw new InvalidOperationException("OASIS_MONGO_CONFORMANCE_URI must point at a throwaway replica set.");
        var database = "oasis_mint_" + Guid.NewGuid().ToString("N")[..12];
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            Security = new SecuritySettings { RecordIdKey = "mongo-last-slot-test-key" }, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
        } };
        var provider = new MongoDBOASIS(connection, database) { OASISDNA = dna };
        try
        {
            // ProviderManager reads its activation settings from here.
            ProviderManager.Instance.OASISDNA = dna;
            ProviderManager.Instance.RegisterProvider(provider);
            var active = await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(provider.ProviderType.Value);
            Assert.IsFalse(active.IsError, active.Message);
            var data = new HolonManager(provider, dna);
            Guid system = Guid.NewGuid();

            // Repeated, because one run can pass by luck when the two requests happen not to overlap.
            for (var round = 0; round < 10; round++)
            {
                var avatar = Guid.NewGuid();
                var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => Task.Run(() =>
                    data.ReserveMintAsync(avatar, MintMeter.Normal, 1, 1, $"key-{i}", $"request-{i}", system, DateTime.UtcNow))));

                Assert.AreEqual(1, results.Count(x => !x.IsError), string.Join(" | ", results.Select(x => x.Message)));
                var view = await data.GetMintAllowanceAsync(avatar, MintMeter.Normal, 1, system, DateTime.UtcNow);
                Assert.IsFalse(view.IsError, view.Message);
                Assert.AreEqual(0, view.Result.Left);
            }
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(provider);
            await new MongoClient(connection).DropDatabaseAsync(database);
        }
    }
}
