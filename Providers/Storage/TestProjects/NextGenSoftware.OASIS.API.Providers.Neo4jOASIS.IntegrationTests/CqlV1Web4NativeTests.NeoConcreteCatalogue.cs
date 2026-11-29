using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NeoProvider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [TestMethod]
    public Task NativeNeoConcreteCatalogueRegistersPhysicalPartitions()
        => RunGroupedDistinctNativeFixture("Neo4jOASIS", false,
            nativeJourneySuffix: "-concrete-catalogue-native.json", nativeJourney: VerifyNeoConcreteCatalogueAsync);

    private static async Task<NativeFixtureJourneyProof> VerifyNeoConcreteCatalogueAsync(
        IOASISStorageProvider provider, List<Guid> owned, Dictionary<string, long> timings)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.AreEqual(0, owned.Count);
        var neo = (NeoProvider)provider;
        var builder = new CosmicModelBuilder();
        builder.UseTablePerConcreteType<ConcreteJourneyRoot>("tpc_kind")
            .HasValue<ConcreteJourneyText>("text").HasValue<ConcreteJourneyFlag>("flag");
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        var manifest = built.Result.ConcreteTypeHierarchies.Single().Manifest;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var registered = await neo.RegisterConcreteTypeManifestAsync(manifest);
        timings.Add("concrete-schema-register", watch.ElapsedMilliseconds);
        Assert.IsFalse(registered.IsError, registered.Message + registered.Exception);
        Assert.IsTrue(registered.IsLoaded && registered.Result.SchemaChanged);

        watch.Restart();
        var persisted = await neo.ReadConcreteTypeCatalogAsync();
        timings.Add("concrete-schema-read", watch.ElapsedMilliseconds);
        Assert.IsFalse(persisted.IsError, persisted.Message + persisted.Exception);
        Assert.IsTrue(persisted.IsLoaded);
        Assert.AreEqual(registered.Result.Catalog.Fingerprint, persisted.Result.Fingerprint);
        CollectionAssert.AreEquivalent(manifest.Partitions.Select(partition => partition.Name).ToArray(),
            persisted.Result.Routes.Where(route => route.ManifestFingerprint == manifest.Fingerprint)
                .Select(route => route.PartitionName).ToArray());
        watch.Restart();
        var repeated = await neo.RegisterConcreteTypeManifestAsync(manifest);
        timings.Add("concrete-schema-repeat", watch.ElapsedMilliseconds);
        Assert.IsFalse(repeated.IsError, repeated.Message + repeated.Exception);
        Assert.IsTrue(repeated.IsLoaded && !repeated.Result.SchemaChanged);
        Assert.AreEqual(persisted.Result.Fingerprint, repeated.Result.Catalog.Fingerprint);
        return new NativeFixtureJourneyProof(3, 0, new Dictionary<string, bool>
        {
            ["explicitRegistrationAcknowledged"] = true,
            ["committedNativeCatalogueReadable"] = true,
            ["registrationIdempotent"] = true
        });
    }
}
