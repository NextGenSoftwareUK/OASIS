using System;
using System.IO;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.Utilities;
using Xunit;
using MongoProvider = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>StorageProviders.ReplicateHolonSavesThroughOutbox against real SQLite and MongoDB.</summary>
public class OrdinarySaveOutboxTests
{
    [Fact]
    public async Task OrdinarySaveCommitsItsDeliveryRowAndAWaitingCallerStillReplicatesInline()
    {
        var uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI");
        Assert.False(string.IsNullOrWhiteSpace(uri), "SUBSCRIPTION_TEST_MONGODB_URI must name an owned replica set.");
        var directory = Directory.CreateTempSubdirectory("oasis-outbox-").FullName;
        var database = "outbox_switch_" + Guid.NewGuid().ToString("N");
        var source = new SqliteProvider($"Data Source={Path.Combine(directory, "source.db")};Pooling=False");
        var target = new MongoProvider(uri, database);
        try
        {
            Assert.False((await source.ActivateProviderAsync()).IsError);
            Assert.False((await target.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA();
            dna.OASIS ??= new NextGenSoftware.OASIS.API.DNA.OASIS();
            dna.OASIS.StorageProviders ??= new StorageProviderSettings();
            dna.OASIS.StorageProviders.ReplicateHolonSavesThroughOutbox = true;
            var providers = new ProviderManager(null, dna) { IsAutoReplicationEnabled = true };
            providers.RegisterProvider(source);
            providers.RegisterProvider(target);
            var list = new[] { new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS), new EnumValue<ProviderType>(ProviderType.MongoDBOASIS) };
            Assert.False(providers.SetAndReplaceAutoReplicationListForProviders(list).IsError);
            var holons = new HolonManager(null, dna, providers);
            var actor = Guid.NewGuid();

            var queued = await holons.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "queued" }, actor,
                saveChildren: false, providerType: ProviderType.SQLLiteDBOASIS);
            Assert.False(queued.IsError, queued.Message + queued.Exception);
            Assert.Null((await target.LoadHolonAsync(queued.Result.Id, loadChildren: false)).Result);
            var binding = await source.CaptureStorageIdentityAsync();
            Assert.False(binding.IsError, binding.Message);
            var outbox = source.GetBoundHolonReplicationOutbox(binding.Result);
            Assert.False(outbox.IsError, outbox.Message);
            var claim = await outbox.Result.ClaimNextAsync(HolonReplicationRoutes.TargetId(ProviderType.MongoDBOASIS),
                "outbox-switch-test", TimeSpan.FromMinutes(1));
            Assert.False(claim.IsError, claim.Message);
            Assert.NotNull(claim.Result);

            OASISRequestContext.WaitForReplication = true;
            var inline = await holons.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "inline" }, actor,
                saveChildren: false, providerType: ProviderType.SQLLiteDBOASIS);
            Assert.False(inline.IsError, inline.Message + inline.Exception);
            Assert.Equal("inline", (await target.LoadHolonAsync(inline.Result.Id, loadChildren: false)).Result.Name);
        }
        finally
        {
            OASISRequestContext.WaitForReplication = false;
            await source.DeActivateProviderAsync();
            await target.DeActivateProviderAsync();
            await new MongoClient(uri).DropDatabaseAsync(database);
            Directory.Delete(directory, true);
        }
    }
}
