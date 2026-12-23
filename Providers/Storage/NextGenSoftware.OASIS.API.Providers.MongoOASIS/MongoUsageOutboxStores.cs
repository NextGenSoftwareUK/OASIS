using System;
using System.Collections.Concurrent;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>
/// Builds the holon-backed usage outbox for tools and hosts that hold a MongoDB connection but no booted OASIS runtime
/// (the operator CLI, integration tests). The store keeps its operations as holons in the given database through
/// <see cref="MongoDBOASIS"/>; there is no collection of its own. One activated provider is shared per connection and database.
/// </summary>
public static class MongoUsageOutboxStores
{
    private static readonly ConcurrentDictionary<(string Connection, string Database), Lazy<MongoDBOASIS>> Providers = new();

    public static HolonUsageOutboxStore Create(string connectionString, string database, string service = "WEB4")
    {
        if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(database))
            throw new ArgumentException("A MongoDB connection string and the OASIS database name are required.");
        var provider = Providers.GetOrAdd((connectionString, database), key => new Lazy<MongoDBOASIS>(() =>
        {
            var created = new MongoDBOASIS(key.Connection, key.Database);
            var activated = created.ActivateProviderAsync().GetAwaiter().GetResult();
            if (activated == null || activated.IsError || !activated.Result)
                throw new InvalidOperationException("MongoDBOASIS could not be activated for the usage outbox.");
            return created;
        })).Value;
        return new HolonUsageOutboxStore(provider, service);
    }
}
