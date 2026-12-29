using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Bson;
using MongoDB.Driver;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>
/// WEB4's own Startup with the subscription ledger configured as on a server, against a real MongoDB replica set: on a new
/// ledger, and on one that already holds delegated-grant operations saved before their grant charge was stored.
/// </summary>
public sealed class SubscriptionStartupNativeTests : IDisposable
{
    private readonly string _database = "startup_" + Guid.NewGuid().ToString("N");
    private readonly string _folder = Directory.CreateTempSubdirectory("oasis-web4-startup-").FullName;
    private readonly string _previousPath = OASISDNAManager.OASISDNAPath;
    private readonly OASISDNA _previousDna = OASISDNAManager.OASISDNA;
    private static string Uri => Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI")!;

    public SubscriptionStartupNativeTests()
    {
        // The settings template every server starts from, with a signing key and no outgoing email.
        var dna = JsonConvert.DeserializeObject<OASISDNA>(System.IO.File.ReadAllText(Template()))!;
        dna.OASIS.Security.SecretKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        dna.OASIS.Email.DisableAllEmails = true;
        // The DNA's own store is the test replica too, so nothing the host starts can reach another database.
        dna.OASIS.StorageProviders.MongoDBOASIS.ConnectionString = Uri;
        dna.OASIS.StorageProviders.MongoDBOASIS.DBName = _database;
        var path = Path.Combine(_folder, "OASIS_DNA.json");
        System.IO.File.WriteAllText(path, JsonConvert.SerializeObject(dna));
        OASISDNAManager.OASISDNAPath = path;
    }

    public void Dispose()
    {
        OASISDNAManager.OASISDNAPath = _previousPath;
        OASISDNAManager.OASISDNA = _previousDna;
        if (!string.IsNullOrWhiteSpace(Uri)) new MongoClient(Uri).DropDatabase(_database);
        Directory.Delete(_folder, recursive: true);
    }

    private static string Template()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            var path = Path.Combine(folder.FullName, "OASIS Architecture", "NextGenSoftware.OASIS.API.DNA", "Default", "OASIS_DNA.json");
            if (System.IO.File.Exists(path)) return path;
        }
        throw new FileNotFoundException("Default/OASIS_DNA.json was not found above " + AppContext.BaseDirectory);
    }

    private IConfiguration Server(bool newInstallation)
    {
        var settings = new Dictionary<string, string?>
        {
            ["SUBSCRIPTION_USAGE_ENABLED"] = "true",
            [SubscriptionMongoConfiguration.ConnectionSetting] = Uri,
            [SubscriptionMongoConfiguration.DatabaseSetting] = _database
        };
        if (newInstallation) settings[SubscriptionMongoConfiguration.InitialStateSetting] = SubscriptionMongoConfiguration.EmptyInstallation;
        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }

    private static ServiceProvider Services(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddLogging();
        new Startup(configuration).ConfigureServices(services);
        return services.BuildServiceProvider();
    }

    [MongoFact]
    public async Task StartupBuildsTheLedgerOnAnEmptyDatabase()
    {
        await using var provider = Services(Server(newInstallation: true));

        provider.GetRequiredService<MongoSubscriptionUsageRepository>().Should().NotBeNull();
        provider.GetRequiredService<ISubscriptionService>().Should().NotBeNull();
        provider.GetRequiredService<PaidOverageBillingService>().Should().NotBeNull();
    }

    [MongoFact]
    public async Task StartupStampsGrantOperationsSavedBeforeTheChargeWasStored()
    {
        var events = new MongoClient(Uri).GetDatabase(_database).GetCollection<BsonDocument>("subscription_usage_events");
        await events.InsertOneAsync(new BsonDocument
        {
            { "OperationId", Guid.NewGuid().ToString("D") }, { "GrantId", Guid.NewGuid().ToString("D") },
            { "UserId", Guid.NewGuid().ToString("D") }, { "ReservedCostUsd", new BsonDecimal128(1.25m) }
        });

        await using var provider = Services(Server(newInstallation: false));
        provider.GetRequiredService<MongoSubscriptionUsageRepository>();

        var stored = await events.Find(new BsonDocument()).SingleAsync();
        stored["ReservedGrantChargeUsd"].ToDecimal().Should().Be(1.25m);
    }

    /// <summary>The whole host: the request pipeline and every hosted service start too.</summary>
    [MongoFact]
    public async Task TheWholeHostStarts()
    {
        using var host = await new HostBuilder()
            .ConfigureAppConfiguration(builder => builder.AddConfiguration(Server(newInstallation: true)))
            .ConfigureWebHost(web => web.UseTestServer().UseStartup<Startup>())
            .StartAsync();

        host.Services.GetRequiredService<ISubscriptionUsageRepository>().Should().NotBeNull();
        await host.StopAsync();
    }
}
