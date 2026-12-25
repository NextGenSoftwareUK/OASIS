using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using MongoSource = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

/// <summary>A real ledger on a throwaway database of a loopback MongoDB replica set; the database is dropped on dispose.</summary>
public sealed class LoopbackLedger : IAsyncDisposable
{
    public LedgerStore Store { get; }
    private readonly MongoClient client;
    private readonly string database;
    private LoopbackLedger(LedgerStore store, MongoClient client, string database) { Store = store; this.client = client; this.database = database; }

    public static async Task<LoopbackLedger> CreateAsync()
    {
        string uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI");
        if (string.IsNullOrWhiteSpace(uri))
            throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must point to a disposable replica set; this is never silently skipped.");
        if (new MongoUrl(uri).Servers.Any(s => s.Host != "127.0.0.1" && s.Host != "localhost"))
            throw new InvalidOperationException("Ledger tests run only against a loopback MongoDB replica set, never a shared cluster.");
        string database = "ledger_test_" + Guid.NewGuid().ToString("N")[..12];
        var provider = new MongoSource(uri, database);
        var activated = await provider.ActivateProviderAsync();
        if (activated.IsError) throw new InvalidOperationException(activated.Message);
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        string recordIdKey = Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        var store = new LedgerStore(new OurWorldHolonStore(new HolonManager(provider, dna, registry), provider, Guid.NewGuid(), recordIdKey));
        return new LoopbackLedger(store, new MongoClient(uri), database);
    }

    public async ValueTask DisposeAsync() => await client.DropDatabaseAsync(database);
}
