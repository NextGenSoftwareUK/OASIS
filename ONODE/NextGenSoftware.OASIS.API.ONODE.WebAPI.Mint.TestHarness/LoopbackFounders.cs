using System.Net;
using System.Text;
using System.Text.Json;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Founders;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using MongoSource = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

/// <summary>
/// Mint quotas and Founders holdings on a throwaway database of a loopback MongoDB replica set. The only stand-in is the
/// chain: a loopback Digital Asset Standard endpoint, read by the shipping DasNftOwners.
/// </summary>
public sealed class LoopbackFounders : IAsyncDisposable
{
    public HolonManager Holons { get; private init; }
    public FounderHoldings Holdings { get; private init; }
    public OASISDNA Dna { get; private init; }
    public Guid SystemAccount { get; private init; }
    /// <summary>The wallet the chain says owns every NFT.</summary>
    public string Owner { get; set; }

    private MongoClient client;
    private string database;
    private HttpListener das;

    public static async Task<LoopbackFounders> CreateAsync()
    {
        string uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI");
        if (string.IsNullOrWhiteSpace(uri))
            throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must point to a disposable replica set; this is never silently skipped.");
        if (new MongoUrl(uri).Servers.Any(s => s.Host != "127.0.0.1" && s.Host != "localhost"))
            throw new InvalidOperationException("These tests run only against a loopback MongoDB replica set, never a shared cluster.");

        string database = "mint_test_" + Guid.NewGuid().ToString("N")[..12];
        var provider = new MongoSource(uri, database);
        var activated = await provider.ActivateProviderAsync();
        if (activated.IsError) throw new InvalidOperationException(activated.Message);

        // The operating system names a free port; a guessed one collides now and then.
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        string dasUrl = $"http://127.0.0.1:{port}/";
        var system = Guid.NewGuid();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.V2, OASISSystemAccountId = system.ToString(),
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        dna.OASIS.StorageProviders.SolanaOASIS = new SolanaOASISSettings { DasRpcUrl = dasUrl };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.RecordIdKey = Convert.ToBase64String(Guid.NewGuid().ToByteArray()) + Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        var holons = new HolonManager(provider, dna, registry);

        var world = new LoopbackFounders
        {
            Holons = holons, Dna = dna, SystemAccount = system,
            Holdings = new FounderHoldings(new HolonFounderRecords(() => dna, () => holons), new DasNftOwners(() => dna)),
            client = new MongoClient(uri), database = database, das = new HttpListener()
        };
        world.das.Prefixes.Add(dasUrl);
        world.das.Start();
        _ = world.ServeAsync();
        return world;
    }

    private async Task ServeAsync()
    {
        while (das.IsListening)
        {
            HttpListenerContext context;
            try { context = await das.GetContextAsync(); }
            catch (Exception) { return; }
            byte[] body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = "oasis", result = new {
                id = "asset", content = new { metadata = new { name = "n", symbol = "s" }, json_uri = "u" },
                compression = new { compressed = false }, ownership = new { owner = Owner } } }));
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(body);
            context.Response.Close();
        }
    }

    public SubscriptionMintAllowance Allowance(MintLimitsConfig limits, string paidPlan) =>
        new(Holons, SystemAccount, limits, _ => Task.FromResult(paidPlan), founderTier: Holdings.TierAsync);

    public async ValueTask DisposeAsync()
    {
        das.Stop();
        await client.DropDatabaseAsync(database);
    }
}
