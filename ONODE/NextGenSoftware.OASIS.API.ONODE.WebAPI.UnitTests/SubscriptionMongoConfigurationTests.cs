using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class SubscriptionMongoConfigurationTests
{
    private static void UseDna(string connection, string database) =>
        NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA = new NextGenSoftware.OASIS.API.DNA.OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                StorageProviders = new NextGenSoftware.OASIS.API.DNA.StorageProviderSettings
                {
                    MongoDBOASIS = new NextGenSoftware.OASIS.API.DNA.MongoDBOASISProviderSettings { ConnectionString = connection, DBName = database }
                }
            }
        };

    [Fact]
    public void AccountingUsesTheMainDnaConnectionAndDatabase()
    {
        UseDna("mongodb://dna.example/", "OASISAPI_DEV");
        var configuration = new ConfigurationBuilder().Build();

        Assert.Equal("mongodb://dna.example/", SubscriptionMongoConfiguration.ConnectionString(configuration));
        Assert.Equal("OASISAPI_DEV", SubscriptionMongoConfiguration.DatabaseName(configuration));
    }

    [Fact]
    public void LegacySeparateAccountingSettingsAreIgnored()
    {
        UseDna("mongodb://dna.example/", "OASISAPI_DEV");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SUBSCRIPTION_MONGODB_CONNECTION_STRING"] = "mongodb://elsewhere.example/",
            ["SUBSCRIPTION_MONGODB_DATABASE"] = "legacy_separate_accounting_database"
        }).Build();

        Assert.Equal("mongodb://dna.example/", SubscriptionMongoConfiguration.ConnectionString(configuration));
        Assert.Equal("OASISAPI_DEV", SubscriptionMongoConfiguration.DatabaseName(configuration));
    }

    [Fact]
    public void MissingMainDatabaseNameFailsClosed()
    {
        UseDna("mongodb://dna.example/", null);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OASIS_DNA_PATH"] = "does-not-exist.json"
        }).Build();

        Assert.Throws<InvalidOperationException>(() => SubscriptionMongoConfiguration.DatabaseName(configuration));
    }

    [Fact]
    public void EmptyInitializationRequiresTheExactAuditedMode()
    {
        var empty = new ConfigurationBuilder().Build();
        var enabled = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [SubscriptionMongoConfiguration.InitialStateSetting] = SubscriptionMongoConfiguration.EmptyInstallation
        }).Build();
        var typo = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [SubscriptionMongoConfiguration.InitialStateSetting] = "empty"
        }).Build();

        Assert.False(SubscriptionMongoConfiguration.InitializeEmptyLedger(empty));
        Assert.True(SubscriptionMongoConfiguration.InitializeEmptyLedger(enabled));
        Assert.Throws<InvalidOperationException>(() => SubscriptionMongoConfiguration.InitializeEmptyLedger(typo));
    }

    [Fact]
    public void ExistingRailwayStripeVariablesOverrideDnaValues()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["STRIPE_SECRET_KEY"] = "sk_existing",
            ["STRIPE_WEBHOOK_SECRET"] = "whsec_existing",
            ["STRIPE_PRICE_GOLD"] = "price_existing"
        }).Build();

        Assert.Equal("sk_existing", SubscriptionStripeConfiguration.SecretKey(configuration));
        Assert.Equal("whsec_existing", SubscriptionStripeConfiguration.WebhookSecret(configuration));
        Assert.Equal("price_existing", SubscriptionStripeConfiguration.PriceId(configuration, "gold"));
        Assert.Null(SubscriptionStripeConfiguration.PriceId(configuration, "unknown"));
    }
}
