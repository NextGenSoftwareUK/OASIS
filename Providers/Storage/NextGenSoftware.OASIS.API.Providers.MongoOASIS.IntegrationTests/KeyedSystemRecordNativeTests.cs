using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Xunit;
using Provider = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests;

/// <summary>
/// A GeoNFT collection record and the HerzID counter are written back over a record another avatar put at their id.
/// MongoDB keeps that avatar as the creator, so the second write is the one that shows the system may still write.
/// </summary>
public sealed class KeyedSystemRecordNativeTests
{
    [Theory]
    [InlineData("GeoNFT.Collectors.v1")]
    [InlineData("HerzSequentialCounter")]
    public async Task TheSystemReplacesAPlantedRecordAndCanWriteItAgain(string key)
    {
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        Assert.Equal(uri, Environment.GetEnvironmentVariable("OASIS_MONGO_REPLICA_SET_CONNECTION"));
        var workspace = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../.."));
        using var lease = File.Open(Path.Combine(workspace, "TestResults/SubscriptionUsageCurrent/cosmic-cql-environment.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        const string name = "cosmic_keyed_record_fixture";
        var client = new MongoClient(uri);
        var provider = new Provider(uri, name);
        try
        {
            Assert.False((await provider.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
            var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            var holons = new HolonManager(provider, dna, providers);
            var id = Guid.NewGuid();
            var attacker = Guid.NewGuid();
            var writer = Guid.NewGuid();
            var planted = await holons.SaveHolonForCallerAsync(new Holon { Id = id, Name = "planted" }, attacker, callerIsWizard: false);
            Assert.False(planted.IsError, planted.Message);

            for (var value = 1; value <= 2; value++)
            {
                var written = await holons.UpdateRecordAsync<int>(id, writer, writer, stored =>
                {
                    var record = stored != null && stored.MetaData.ContainsKey(key) ? stored
                        : new Holon { Id = id, Name = "system record", CreatedByAvatarId = writer, MetaData = new Dictionary<string, object>() };
                    record.MetaData[key] = value.ToString();
                    if (key.StartsWith("GeoNFT", StringComparison.Ordinal)) record.MetaData["oasisEntityType"] = "geoNftCollection";
                    return new OASISResult<SystemRecordDecision<int>>(SystemRecordDecision<int>.Write(record, value));
                });
                Assert.False(written.IsError, written.Message);
            }
        }
        finally
        {
            await provider.DeActivateProviderAsync();
            await client.DropDatabaseAsync(name);
        }
    }
}
