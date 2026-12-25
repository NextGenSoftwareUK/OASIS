using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>A second store holding an old copy never answers a read, by any route that can choose it.</summary>
public sealed class CopyReadTests
{
    public static TheoryData<string, string> Cases()
    {
        var cases = new TheoryData<string, string>();
        foreach (var route in new[] { "failover", "balancing", "scope", "named" })
            foreach (var change in new[] { "changed", "deleted" })
                cases.Add(route, change);
        return cases;
    }

    [Theory]
    [InlineData("failover")]
    [InlineData("balancing")]
    public async Task SaveReachesTheMainStoreOrFails(string route)
    {
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        if (Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") != uri)
            throw new InvalidOperationException("The save check requires the owned MongoDB runner.");
        var database = "hyperdrive_copy_" + Guid.NewGuid().ToString("N");
        var directory = Directory.CreateTempSubdirectory("oasis-copy-save-");
        var check = new MongoDBOASIS(uri, database);
        var main = route == "failover"
            ? new MongoDBOASIS("mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=1000", database)
            : check;
        try
        {
            using var copy = new SQLLiteDBOASIS($"Data Source={Path.Combine(directory.FullName, "copy.db")};Pooling=False");
            Assert.False((await check.ActivateProviderAsync()).IsError);
            Assert.False((await copy.ActivateProviderAsync()).IsError);
            // The unreachable store stays marked active, so requests reach it and fail there.
            if (route == "failover") main.IsProviderActivated = true;
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
            var providers = new ProviderManager(null, dna);
            providers.RegisterProvider(main);
            providers.RegisterProvider(copy);
            providers.IsAutoReplicationEnabled = false;
            providers.IsAutoFailOverEnabled = route == "failover";
            providers.IsAutoLoadBalanceEnabled = route == "balancing";
            Assert.False(providers.SetAndReplaceAutoFailOverListForProviders(new[] { main.ProviderType, copy.ProviderType }.ToList()).IsError);
            Assert.False(providers.SetAndReplaceAutoLoadBalanceListForProviders(new[] { copy.ProviderType }.ToList()).IsError);
            var id = Guid.NewGuid();

            var saved = await new HolonManager(main, dna, providers).SaveHolonAsync(new Holon { Id = id, Name = "new" }, Guid.NewGuid());

            Assert.Null((await copy.LoadHolonAsync(id, loadChildren: false)).Result);
            if (route == "failover") Assert.True(saved.IsError, saved.Message);
            else
            {
                Assert.False(saved.IsError, saved.Message);
                Assert.Equal("new", (await check.LoadHolonAsync(id, loadChildren: false)).Result?.Name);
            }
        }
        finally
        {
            try { await new MongoClient(uri).DropDatabaseAsync(database); }
            finally { directory.Delete(recursive: true); }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task OldCopyIsNeverRead(string route, string change)
    {
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        if (Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") != uri)
            throw new InvalidOperationException("The copy read check requires the owned MongoDB runner.");
        var database = "hyperdrive_copy_" + Guid.NewGuid().ToString("N");
        var directory = Directory.CreateTempSubdirectory("oasis-copy-read-");
        var seed = new MongoDBOASIS(uri, database);
        // An unreachable main store is how the failover route is reached.
        var main = route == "failover"
            ? new MongoDBOASIS("mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=1000", database)
            : seed;
        try
        {
            using var copy = new SQLLiteDBOASIS($"Data Source={Path.Combine(directory.FullName, "copy.db")};Pooling=False");
            Assert.False((await seed.ActivateProviderAsync()).IsError);
            Assert.False((await copy.ActivateProviderAsync()).IsError);
            var id = Guid.NewGuid();
            var old = await copy.SaveHolonAsync(new Holon { Id = id, Name = "old copy" });
            Assert.False(old.IsError, old.Message);
            if (change == "changed")
                Assert.False((await seed.SaveHolonAsync(new Holon { Id = id, Name = "current" })).IsError);

            // The unreachable store stays marked active, so requests reach it and fail there.
            if (route == "failover") main.IsProviderActivated = true;
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
            var providers = new ProviderManager(null, dna);
            providers.RegisterProvider(main);
            providers.RegisterProvider(copy);
            providers.IsAutoReplicationEnabled = false;
            providers.IsAutoFailOverEnabled = route is "failover" or "scope";
            providers.IsAutoLoadBalanceEnabled = route is "balancing" or "scope";
            Assert.False(providers.SetAndReplaceAutoFailOverListForProviders(new[] { main.ProviderType, copy.ProviderType }.ToList()).IsError);
            Assert.False(providers.SetAndReplaceAutoLoadBalanceListForProviders(new[] { copy.ProviderType }.ToList()).IsError);
            if (route == "scope")
            {
                // Saved avatar routing and per-request routing both arrive as a scope like this one.
                var scope = providers.CreateRoutingScope(new ProviderRoutingOverrides(), ProviderType.SQLLiteDBOASIS);
                Assert.False(scope.IsError, scope.Message);
                providers = scope.Result;
            }

            var loaded = await new HolonManager(main, dna, providers).LoadHolonAsync(id, loadChildren: false,
                providerType: route == "named" ? ProviderType.SQLLiteDBOASIS : ProviderType.Default);

            Assert.NotEqual("old copy", loaded.Result?.Name);
            if (route is "failover" or "named") Assert.True(loaded.IsError, loaded.Message);
            else if (change == "changed") Assert.Equal("current", loaded.Result?.Name);
            else Assert.Null(loaded.Result);
        }
        finally
        {
            try { await new MongoClient(uri).DropDatabaseAsync(database); }
            finally { directory.Delete(recursive: true); }
        }
    }
}
