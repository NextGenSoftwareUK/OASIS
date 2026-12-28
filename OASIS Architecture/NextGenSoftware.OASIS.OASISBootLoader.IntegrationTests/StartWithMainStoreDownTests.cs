using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.OASISBootLoader.IntegrationTests;

/// <summary>A node that starts while its main store is down uses no other store in its place, and takes the main store up
/// by itself once it answers. Runs on its own: the boot loader is process-wide.</summary>
public sealed class StartWithMainStoreDownTests
{
    [Fact]
    [Trait("Category", "OutageStart")]
    public async Task ANodeStartedWithMongoDownReturnsToItWithoutARestart()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO");
        var container = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO_CONTAINER");
        Assert.False(string.IsNullOrWhiteSpace(uri), "OASIS_OUTAGE_MONGO is required.");
        Assert.False(string.IsNullOrWhiteSpace(container), "OASIS_OUTAGE_MONGO_CONTAINER is required.");

        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        const string template = "OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json";
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, template))) folder = folder.Parent;
        Assert.NotNull(folder);
        var loaded = await OASISDNAManager.LoadDNAAsync(Path.Combine(folder!.FullName, template));
        Assert.False(loaded.IsError, loaded.Message);
        var dna = loaded.Result;
        var storage = dna.OASIS.StorageProviders;
        storage.AutoFailOverProviders = "MongoDBOASIS, SQLLiteDBOASIS";
        storage.AutoReplicationProviders = "MongoDBOASIS";
        storage.AutoLoadBalanceProviders = "MongoDBOASIS";
        storage.MongoDBOASIS.ConnectionString = uri;
        storage.MongoDBOASIS.DBName = "start_" + Guid.NewGuid().ToString("N");
        var sqlite = Path.Combine(Directory.CreateTempSubdirectory("start-").FullName, "stand-in.db");
        storage.SQLLiteDBOASIS.ConnectionString = $"Data Source={sqlite};Pooling=False";
        dna.OASIS.OASISHyperDriveConfig.WaitForMainStore = "On";

        void Docker(string command)
        {
            using var process = Process.Start("docker", command + " " + container)!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        Docker("stop");
        try
        {
            await OASISBootLoader.BootOASISAsync(dna);
            var down = await OASISBootLoader.GetAndActivateDefaultStorageProviderAsync();
            Assert.True(down.IsError, "A start with the main store down must not succeed on another store.");
            Assert.Contains("unavailable", down.Message);
            Assert.Null(ProviderManager.Instance.CurrentStorageProvider);
        }
        finally { Docker("start"); }

        var waited = Stopwatch.StartNew();
        var back = await OASISBootLoader.GetAndActivateDefaultStorageProviderAsync();
        while (back.IsError && waited.Elapsed < TimeSpan.FromSeconds(90))
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            back = await OASISBootLoader.GetAndActivateDefaultStorageProviderAsync();
        }

        Assert.False(back.IsError, back.Message);
        Assert.Equal(ProviderType.MongoDBOASIS, back.Result.ProviderType.Value);
        Assert.Equal(ProviderType.MongoDBOASIS, ProviderManager.Instance.CurrentStorageProviderType.Value);
    }
}
