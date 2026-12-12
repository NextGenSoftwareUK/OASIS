using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS.IntegrationTests;

/// <summary>
/// The shared FT.SEARCH breadth and the public-only mirror invariants on a real Dragonfly, Valkey (valkey-search) or Redis Stack.
/// OASIS_REDIS_SEARCH_ENDPOINT = host:port of a disposable engine; OASIS_REDIS_SEARCH_ENGINE = dragonfly | valkey | redisstack.
/// </summary>
[TestClass, DoNotParallelize]
public class RedisSearchMirrorNativeTests
{
    private static readonly Guid Actor = Guid.NewGuid();

    private static string Endpoint => Environment.GetEnvironmentVariable("OASIS_REDIS_SEARCH_ENDPOINT") ?? throw new InvalidOperationException("OASIS_REDIS_SEARCH_ENDPOINT is required.");
    private static RediSearchEngineFeatures Features => Environment.GetEnvironmentVariable("OASIS_REDIS_SEARCH_ENGINE") == "valkey"
        ? RediSearchEngineFeatures.None : RediSearchEngineFeatures.SuffixAndInfix;

    private static RedisOASIS Create(string prefix, bool mirror)
    {
        var provider = new RedisOASIS(Endpoint + ",abortConnect=true,connectRetry=0",
            () => PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("OASIS_REDIS_STORAGE_ENCRYPTION_KEY"), prefix);
        return mirror ? provider.UseSearchMirror(Features) : provider;
    }

    private static Holon Make(string name, bool isPublic, long rank, bool ripe, string tag) => new()
    {
        Id = Guid.NewGuid(), Name = name, IsPublic = isPublic, CreatedByAvatarId = Actor,
        MetaData = new Dictionary<string, object> { ["rank"] = rank, ["ripe"] = ripe, ["tag"] = tag }
    };

    private static CosmicQuery<Holon> Query(Guid[] ids) => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.RedisOASIS).Result)
        .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Actor, ProviderType.RedisOASIS, ids).Result).Result;

    private static async Task<string[]> Names(RedisOASIS provider, CosmicQuery<Holon> query)
    {
        var plan = CosmicQueryPlanner.Plan(query, ProviderType.RedisOASIS, new[] { new CosmicQueryTarget(ProviderType.RedisOASIS, provider.QueryCapabilities) });
        Assert.IsFalse(plan.IsError, plan.Message);
        var result = await provider.ExecuteCosmicQueryAsync(plan.Result);
        Assert.IsFalse(result.IsError, result.ErrorCode + " " + result.Message + result.Exception);
        return result.Result.Select(r => r.Name).ToArray();
    }

    private static Task<string[]> Names(RedisOASIS provider, NextGenSoftware.OASIS.Common.OASISResult<CosmicQuery<Holon>> query)
    {
        Assert.IsFalse(query.IsError, query.Message);
        return Names(provider, query.Result);
    }

    private static void Refused(RedisOASIS provider, NextGenSoftware.OASIS.Common.OASISResult<CosmicQuery<Holon>> query) => Refused(provider, query.Result);

    private static void Refused(RedisOASIS provider, CosmicQuery<Holon> query)
    {
        var plan = CosmicQueryPlanner.Plan(query, ProviderType.RedisOASIS, new[] { new CosmicQueryTarget(ProviderType.RedisOASIS, provider.QueryCapabilities) });
        Assert.IsTrue(plan.IsError, "An operation the engine cannot express exactly must be refused, never approximated.");
    }

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task PublicMirrorBreadthAndInvariants()
    {
        var prefix = "cql-search-" + Guid.NewGuid().ToString("N")[..8] + "/";
        // Public data saved before the mirror existed must be found after the index is created (backfill).
        var fig = Make("Fig", true, 40, true, "t4");
        using (var plain = Create(prefix, false))
        {
            Assert.IsFalse((await plain.ActivateProviderAsync()).IsError);
            Assert.IsFalse((await plain.SaveHolonAsync(fig)).IsError);
        }
        using var provider = Create(prefix, true);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message + activated.Exception);
        var apple = Make("Apple", true, 0, true, "t0"); var banana = Make("Banana", true, 10, false, "t1");
        var lower = Make("apple", true, 30, true, "t3"); var damson = Make("Damson", false, 20, false, "t2");
        var all = new[] { apple, banana, lower, damson };
        foreach (var holon in all) Assert.IsFalse((await provider.SaveHolonAsync(holon)).IsError);
        var ids = all.Select(h => h.Id).Append(fig.Id).ToArray();
        CollectionAssert.AreEqual(new[] { "Apple", "Banana", "Fig", "apple" }, await Names(provider, Query(ids).OrderBy(h => h.Name)), "Private holons stay identity-only; ordinal order.");
        CollectionAssert.AreEqual(new[] { "Apple" }, await Names(provider, Query(ids).Where(h => h.Name == "Apple")));
        CollectionAssert.AreEqual(new[] { "Banana", "Fig", "apple" }, await Names(provider, Query(ids).Where(h => h.Name != "Apple").Result.OrderBy(h => h.Name)));
        CollectionAssert.AreEqual(new[] { "Apple" }, await Names(provider, Query(ids).Where(h => h.Name.StartsWith("App", StringComparison.Ordinal))));
        CollectionAssert.AreEqual(new[] { "Banana" }, await Names(provider, Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "tag") == "t1")));
        CollectionAssert.AreEqual(new[] { "Apple", "Fig", "apple" }, await Names(provider, Query(ids).Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true).Result.OrderBy(h => h.Name)));
        CollectionAssert.AreEqual(new[] { "Banana" }, await Names(provider, Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 10)));
        CollectionAssert.AreEqual(new[] { "Apple", "Banana" }, await Names(provider, Query(ids).Where(h => h.Name == "Apple" || h.Name == "Banana").Result.OrderBy(h => h.Name)));
        CollectionAssert.AreEqual(new[] { "Banana", "Fig" }, await Names(provider, Query(ids).Where(h => !(h.Name == "Apple" || h.Name == "apple")).Result.OrderBy(h => h.Name)));
        CollectionAssert.AreEqual(new[] { "Banana" }, await Names(provider, Query(ids).OrderBy(h => h.Name).Result.Skip(1).Result.Take(1)));
        if (Features.HasFlag(RediSearchEngineFeatures.SuffixAndInfix))
        {
            CollectionAssert.AreEqual(new[] { "Apple", "apple" }, await Names(provider, Query(ids).Where(h => h.Name.EndsWith("ple", StringComparison.Ordinal)).Result.OrderBy(h => h.Name)));
            CollectionAssert.AreEqual(new[] { "Banana" }, await Names(provider, Query(ids).Where(h => h.Name.Contains("nan", StringComparison.Ordinal))));
        }
        else
        {
            Refused(provider, Query(ids).Where(h => h.Name.EndsWith("ple", StringComparison.Ordinal)).Result);
            Refused(provider, Query(ids).Where(h => h.Name.Contains("nan", StringComparison.Ordinal)).Result);
        }
        Refused(provider, Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 10).Result);

        var raw = (await ConnectionMultiplexer.ConnectAsync(Endpoint)).GetDatabase();
        string Mirror(Guid id) => "oasis-search/" + prefix + "holon/" + id.ToString("N");
        Assert.IsTrue(await raw.KeyExistsAsync(Mirror(apple.Id)));
        Assert.IsFalse(await raw.KeyExistsAsync(Mirror(damson.Id)), "A private holon is never mirrored.");

        // The mirror never outlives public status: made private, soft-deleted or hard-deleted, its entry is gone.
        apple.IsPublic = false;
        Assert.IsFalse((await provider.SaveHolonAsync(apple)).IsError);
        Assert.IsFalse(await raw.KeyExistsAsync(Mirror(apple.Id)), "Made private: mirror removed in the same write.");
        CollectionAssert.AreEqual(new[] { "Banana", "Fig", "apple" }, await Names(provider, Query(ids).OrderBy(h => h.Name)));
        Assert.IsFalse((await provider.DeleteHolonAsync(banana.Id)).IsError);
        Assert.IsFalse(await raw.KeyExistsAsync(Mirror(banana.Id)), "Tombstoned: mirror removed.");
        Assert.IsFalse((await provider.DeleteHolonSoftAsync(lower.Id, false)).IsError);
        Assert.IsFalse(await raw.KeyExistsAsync(Mirror(lower.Id)), "Hard-deleted: mirror removed.");

        // A stale mirror entry for a record that is no longer public can never leak: the canonical record decides.
        await raw.ExecuteAsync("JSON.SET", Mirror(damson.Id), "$", "{\"q\":\"1\",\"id\":\"" + damson.Id.ToString("N") + "\",\"n\":\"Damson\"}");
        CollectionAssert.AreEqual(new[] { "Fig" }, await Names(provider, Query(ids).OrderBy(h => h.Name)), "Stale entry dropped on re-read.");
        await raw.KeyDeleteAsync(Mirror(damson.Id));

        // A value the mirror cannot represent exactly fails loudly instead of answering approximately.
        var wide = Make(new string('w', 300), true, 1, true, "t9");
        Assert.IsFalse((await provider.SaveHolonAsync(wide)).IsError);
        var plan = CosmicQueryPlanner.Plan(Query(ids.Append(wide.Id).ToArray()), ProviderType.RedisOASIS, new[] { new CosmicQueryTarget(ProviderType.RedisOASIS, provider.QueryCapabilities) });
        var refused = await provider.ExecuteCosmicQueryAsync(plan.Result);
        Assert.IsTrue(refused.IsError);
        Assert.AreEqual("CQL_QUERY_UNSUPPORTED_DATA", refused.ErrorCode);
        Assert.IsFalse((await provider.DeleteHolonSoftAsync(wide.Id, false)).IsError);
        CollectionAssert.AreEqual(new[] { "Fig" }, await Names(provider, Query(ids).OrderBy(h => h.Name)));
        foreach (var holon in new Holon[] { apple, banana, lower, damson, fig }) await provider.DeleteHolonSoftAsync(holon.Id, false);
        await raw.ExecuteAsync("FT.DROPINDEX", "oasis-search-idx/" + prefix);
    }
}
