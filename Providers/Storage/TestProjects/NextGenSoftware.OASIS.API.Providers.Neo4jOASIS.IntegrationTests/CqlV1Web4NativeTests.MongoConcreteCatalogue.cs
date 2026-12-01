using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using MongoProvider = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [TestMethod]
    public Task NativeMongoConcreteCatalogueCreatesOwnedCollections()
        => RunGroupedDistinctNativeFixture("MongoDBOASIS", false,
            nativeJourneySuffix: "-concrete-catalogue-native.json", nativeSourceJourney: VerifyMongoConcreteCatalogueAsync);

    private static async Task<NativeFixtureJourneyProof> VerifyMongoConcreteCatalogueAsync(IOASISStorageProvider provider,
        string work, string database, MongoClient? client, Dictionary<string, long> timings, List<Guid> owned)
    {
        Assert.IsNotNull(client);
        Assert.AreEqual(0, owned.Count);
        var mongo = (MongoProvider)provider;
        var builder = new CosmicModelBuilder();
        builder.UseTablePerConcreteType<ConcreteJourneyRoot>("tpc_kind")
            .HasValue<ConcreteJourneyText>("text").HasValue<ConcreteJourneyFlag>("flag");
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        var manifest = built.Result.ConcreteTypeHierarchies.Single().Manifest;
        var started = System.Diagnostics.Stopwatch.StartNew();
        var first = await mongo.RegisterConcreteTypeManifestAsync(manifest);
        timings.Add("concrete-schema-register", started.ElapsedMilliseconds);
        Assert.IsFalse(first.IsError, first.Message + first.Exception);
        Assert.IsTrue(first.IsLoaded && first.Result.SchemaChanged);
        Assert.AreEqual(manifest.Fingerprint, first.Result.ManifestFingerprint);

        var native = client.GetDatabase(database);
        using var cursor = await native.ListCollectionsAsync();
        var collections = (await cursor.ToListAsync()).Select(row => row["name"].AsString).ToHashSet(StringComparer.Ordinal);
        Assert.IsTrue(manifest.Partitions.All(partition => collections.Contains(partition.Name)));
        var persisted = await native.GetCollection<BsonDocument>("CosmicConcreteTypeCatalog")
            .Find(new BsonDocument("_id", manifest.RootContractIdentity), new FindOptions { MaxTime = TimeSpan.FromSeconds(3) })
            .Limit(2).ToListAsync();
        Assert.AreEqual(manifest.Fingerprint, persisted.Single()["ManifestFingerprint"].AsString);

        started.Restart();
        var repeated = await mongo.RegisterConcreteTypeManifestAsync(manifest);
        timings.Add("concrete-schema-repeat", started.ElapsedMilliseconds);
        Assert.IsFalse(repeated.IsError, repeated.Message + repeated.Exception);
        Assert.IsTrue(repeated.IsLoaded && !repeated.Result.SchemaChanged);
        Assert.AreEqual(first.Result.Catalog.Fingerprint, repeated.Result.Catalog.Fingerprint);

        return new NativeFixtureJourneyProof(3, 0, new Dictionary<string, bool>
        {
            ["explicitRegistrationAcknowledged"] = true,
            ["actualPartitionsAndCatalogPersisted"] = true,
            ["registrationIdempotent"] = true
        });
    }
}
