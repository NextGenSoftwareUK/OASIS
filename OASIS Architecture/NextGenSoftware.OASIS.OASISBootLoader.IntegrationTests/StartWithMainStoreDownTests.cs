using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.OASISBootLoader.IntegrationTests;

/// <summary>A node that starts while the first store in its list is down starts on the next healthy one and works.
/// Runs on its own: the boot loader is process-wide.</summary>
public sealed class StartWithMainStoreDownTests
{
    [Fact]
    [Trait("Category", "OutageStart")]
    public async Task ANodeStartedWithItsFirstStoreDownWorksOnTheNext()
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
            Assert.NotNull(down.Result);
            Assert.Equal(ProviderType.SQLLiteDBOASIS, ProviderManager.Instance.CurrentStorageProviderType.Value);
            var holons = new HolonManager(ProviderManager.Instance.CurrentStorageProvider);
            var saved = await holons.SaveHolonAsync(new Holon { Name = "made while down" }, Guid.NewGuid());
            Assert.False(saved.IsError, saved.Message);
        }
        finally { Docker("start"); }
    }
}
