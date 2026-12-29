using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

/// <summary>Booting sets process-wide state, so nothing else runs alongside it.</summary>
[CollectionDefinition("sqlite-only-boot", DisableParallelization = true)]
public sealed class SqliteOnlyBootCollection { }

/// <summary>A HyperDrive V2 node with one local SQLite store: no MongoDB and no replication until a second store is
/// added.</summary>
[Collection("sqlite-only-boot")]
public sealed class SqliteOnlyBootTests
{
    private const string Sqlite = "SQLLiteDBOASIS";

    [Fact]
    [Trait("Category", "SqliteOnly")]
    public async Task BootsFromASqliteOnlyDnaAndSavesLoadsAndDeletes()
    {
        var previousPath = OASISDNAManager.OASISDNAPath;
        var previousDna = OASISDNAManager.OASISDNA;
        var folder = Directory.CreateTempSubdirectory("oasis-sqlite-only-").FullName;
        try
        {
            var path = Path.Combine(folder, "OASIS_DNA.json");
            File.WriteAllText(path, SqliteOnlyDna(Path.Combine(folder, "oasis.db")));

            var boot = await Boot.BootOASISAsync(path);
            Assert.False(boot.IsError, boot.Message);
            Assert.True(boot.Result, boot.Message);

            var routing = ProviderManager.Instance;
            Assert.Equal(ProviderType.SQLLiteDBOASIS, routing.CurrentStorageProviderType.Value);
            Assert.False(routing.IsAutoReplicationEnabled);
            Assert.Empty(routing.GetProvidersThatAreAutoReplicating());
            Assert.Equal(ProviderType.SQLLiteDBOASIS, Assert.Single(routing.GetAllRegisteredProviders()).ProviderType.Value);

            var actor = Guid.Parse(OASISDNAManager.OASISDNA.OASIS.OASISSystemAccountId);
            var holons = HolonManager.Instance;

            var saved = await holons.SaveHolonAsync(new Holon { Name = "first" }, actor);
            Assert.False(saved.IsError, saved.Message);
            var id = saved.Result.Id;
            Assert.NotEqual(Guid.Empty, id);

            var loaded = await holons.LoadHolonAsync(id, loadChildren: false);
            Assert.False(loaded.IsError, loaded.Message);
            Assert.Equal("first", loaded.Result.Name);

            loaded.Result.Name = "second";
            var updated = await holons.SaveHolonAsync(loaded.Result, actor);
            Assert.False(updated.IsError, updated.Message);
            Assert.Equal("second", (await holons.LoadHolonAsync(id, loadChildren: false)).Result.Name);

            var deleted = await holons.DeleteHolonAsync(id, actor, softDelete: false);
            Assert.False(deleted.IsError, deleted.Message);
            Assert.Null((await holons.LoadHolonAsync(id, loadChildren: false, allowMissing: true)).Result);

            var second = await holons.SaveHolonAsync(new Holon { Name = "soft" }, actor);
            Assert.False(second.IsError, second.Message);
            var softDeleted = await holons.DeleteHolonAsync(second.Result.Id, actor);
            Assert.False(softDeleted.IsError, softDeleted.Message);
        }
        finally
        {
            try
            {
                await Boot.ShutdownOASISAsync();
            }
            finally
            {
                // Later WebApplicationFactory hosts share these statics and reload the path.
                OASISDNAManager.OASISDNAPath = previousPath;
                OASISDNAManager.OASISDNA = previousDna;
                SqliteConnection.ClearAllPools();
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    // The shipped default DNA with only the settings a single local store needs changed.
    private static string SqliteOnlyDna(string database)
    {
        var dna = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OASIS_DNA.json")));
        var oasis = (JObject)dna["OASIS"]!;
        oasis["HyperDriveMode"] = HyperDriveModes.V2;

        var hyperDrive = (JObject)oasis["OASISHyperDriveConfig"]!;
        hyperDrive["IsEnabled"] = true;
        hyperDrive["AutoFailoverEnabled"] = true;
        hyperDrive["AutoFailoverProviders"] = new JArray(Sqlite);
        hyperDrive["AutoLoadBalancingEnabled"] = true;
        hyperDrive["LoadBalancingProviders"] = new JArray(Sqlite);
        hyperDrive["AutoReplicationEnabled"] = false;
        hyperDrive["AutoReplicationProviders"] = new JArray();

        var storage = (JObject)oasis["StorageProviders"]!;
        storage["AutoReplicationEnabled"] = false;
        storage["AutoReplicationProviders"] = "";
        foreach (var list in new[] { "AutoFailOverProviders", "AutoLoadBalanceProviders", "AutoFailOverLocalProviders",
            "AutoFailOverProvidersForAvatarLogin", "AutoFailOverProvidersForCheckIfEmailAlreadyInUse",
            "AutoFailOverProvidersForCheckIfUsernameAlreadyInUse", "AutoFailOverProvidersForCheckIfOASISSystemAccountExists" })
            storage[list] = Sqlite;
        storage[Sqlite]!["ConnectionString"] = "Data Source=" + database;

        return dna.ToString();
    }
}
