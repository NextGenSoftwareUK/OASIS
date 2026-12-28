using System;
using System.Collections.Generic;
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
        var uri = Environment.GetEnvironmentVariable("OASIS_MONGO_REPLICA_SET_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(uri), "OASIS_MONGO_REPLICA_SET_CONNECTION must name a local replica set.");
        // This test drops its database: it never runs against a server on another machine.
        Assert.All(new MongoUrl(uri).Servers, server => Assert.Contains(server.Host, new[] { "localhost", "127.0.0.1" }));
        var name = "cosmic_keyed_" + Guid.NewGuid().ToString("N");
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
