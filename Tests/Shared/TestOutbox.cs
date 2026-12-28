using System;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>The usage outbox for tests: holons in the named disposable test database. A new store is a fresh view, like a restart.</summary>
internal static class TestOutbox
{
    public static HolonUsageOutboxStore Create(string connection, string database, string service = "WEB4")
    {
        var provider = new MongoDBOASIS(connection, database);
        var activated = provider.ActivateProviderAsync().GetAwaiter().GetResult();
        if (activated == null || activated.IsError || !activated.Result)
            throw new InvalidOperationException("MongoDBOASIS could not be activated for the usage outbox test.");
        return new HolonUsageOutboxStore(provider, service);
    }
}
