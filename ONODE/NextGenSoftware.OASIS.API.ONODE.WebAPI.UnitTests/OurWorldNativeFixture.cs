using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using MongoSource = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>Runs only where CI (or a developer) supplies the disposable loopback MongoDB replica set; every other run reports these
/// tests as skipped with this reason, and the Our World workflow fails if any of them is skipped.</summary>
public sealed class OurWorldNativeFactAttribute : FactAttribute
{
    public const string Variable = "SUBSCRIPTION_TEST_MONGODB_URI";
    public OurWorldNativeFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = "Needs the disposable MongoDB replica set named by " + Variable + " (CI: mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs).";
    }
}

/// <summary>One real MongoDB provider on the replica set, a HyperDrive V2 manager over it, and the Our World holon store owned by a
/// throwaway system account. The provider's database is a disposable name that is dropped on disposal; no feature code names a database.</summary>
public sealed class OurWorldNativeFixture : IAsyncDisposable
{
    private readonly MongoClient client;
    private readonly string database, uri;
    public OurWorldHolonStore Store { get; }
    public NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider Provider { get; }
    public Guid Actor { get; }

    private OurWorldNativeFixture(MongoClient client, string uri, string database, MongoSource provider, Guid actor)
    {
        this.client = client; this.uri = uri; this.database = database; Actor = actor; Provider = provider;
        Store = Build(provider, actor);
    }

    /// <summary>A second server on the same database: its own provider, manager and store.</summary>
    public OurWorldHolonStore AnotherServer()
    {
        var provider = new MongoSource(uri, database);
        var activated = provider.ActivateProviderAsync().GetAwaiter().GetResult();
        Assert.False(activated.IsError, activated.Message);
        return Build(provider, Actor);
    }

    private static OurWorldHolonStore Build(MongoSource provider, Guid actor)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        return new OurWorldHolonStore(new HolonManager(provider, dna, registry), provider, actor);
    }

    public static async Task<OurWorldNativeFixture> Create(string label)
    {
        string uri = Environment.GetEnvironmentVariable(OurWorldNativeFactAttribute.Variable)
            ?? throw new InvalidOperationException("The disposable MongoDB replica set is required.");
        if (new MongoUrl(uri).Servers.Any(s => s.Host != "127.0.0.1" && s.Host != "localhost"))
            throw new InvalidOperationException("Our World native tests run only against a loopback replica set, never a shared cluster.");
        string database = "ourworld_" + label + "_" + Guid.NewGuid().ToString("N");
        var client = new MongoClient(uri);
        Assert.DoesNotContain(database, await (await client.ListDatabaseNamesAsync()).ToListAsync());
        var provider = new MongoSource(uri, database);
        var activated = await provider.ActivateProviderAsync();
        Assert.False(activated.IsError, activated.Message);
        return new OurWorldNativeFixture(client, uri, database, provider, Guid.NewGuid());
    }

    public async ValueTask DisposeAsync()
    {
        await client.DropDatabaseAsync(database);
        Assert.DoesNotContain(database, await (await client.ListDatabaseNamesAsync()).ToListAsync());
    }
}
