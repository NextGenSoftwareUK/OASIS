using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task NativeOwnerUniqueIndexAdmitsDifferentOwnersAndRejectsSameOwner(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyOwnerUniqueIndex,
            nativeJourneySuffix: "-owner-unique-index-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyOwnerUniqueIndex(IOASISStorageProvider provider,
        List<Guid> owned, Dictionary<string, long> timings)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var adapter = (ICosmicQueryStorageProvider)provider;
        var builder = new CosmicModelBuilder();
        var entity = builder.Entity<UniqueIndexHolon>();
        entity.Property(row => row.Label).HasMetadataKey("owner_unique_label");
        entity.HasOwnerUniqueIndex("owner_unique_label", CosmicNativeUniqueIndexPolicy.NativeStoredDomainIgnoreMissingAndNull,
            row => row.Label);
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        var model = built.Result;
        var declaration = model.Indexes.Single();
        Assert.AreEqual("StoredOwner", declaration.Scope);
        Assert.IsFalse(declaration.FullLogicalUniqueCoverage);
        var native = (ICosmicNativeIndexSchemaProvider)provider;
        var denied = await new CosmicNativeIndexOperator(model, native, new IndexHostAdmission(false))
            .ExecuteAsync(declaration, CosmicNativeIndexOperation.Create);
        Assert.AreEqual("COSMIC_MODEL_INDEX_OPERATOR_REQUIRED", denied.ErrorCode);

        var operation = new CosmicNativeIndexOperator(model, native, new IndexHostAdmission(true));
        var before = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Inspect);
        Assert.IsFalse(before.IsError, before.Message);
        Assert.IsFalse(before.Result.Exists);
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
        } };
        var providers = new ProviderManager(null, dna)
        {
            IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false
        };
        var manager = new HolonManager(provider, dna, providers);
        var firstOwner = Guid.NewGuid();
        var secondOwner = Guid.NewGuid();
        var label = "scope_" + Guid.NewGuid().ToString("N");

        UniqueIndexHolon Record(Guid actor)
        {
            var id = Guid.NewGuid();
            owned.Add(id);
            return new UniqueIndexHolon
            {
                Id = id, Name = id.ToString("D"), CreatedByAvatarId = actor, Label = label,
                IsNewHolon = true, IsPublic = false, IsActive = true, Version = 1, VersionId = Guid.NewGuid()
            };
        }
        var first = Record(firstOwner);
        var other = Record(secondOwner);
        var duplicate = Record(firstOwner);

        async Task<bool> Save(UniqueIndexHolon row, string phase)
        {
            var access = CosmicQueryReadAccess.OwnerOrPublic(row.CreatedByAvatarId);
            Assert.IsFalse(access.IsError, access.Message);
            var opened = CosmicSession.Create(manager, adapter, access.Result, model);
            Assert.IsFalse(opened.IsError, opened.Message + opened.Exception);
            using var writer = opened.Result;
            var staged = writer.Add(row);
            Assert.IsFalse(staged.IsError, staged.Message + staged.Exception);
            var elapsed = Stopwatch.StartNew();
            var result = await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            timings.Add(phase, elapsed.ElapsedMilliseconds);
            if (result.IsError)
            {
                Assert.IsFalse(result.IsSaved);
                return false;
            }
            Assert.IsTrue(result.IsSaved);
            return true;
        }

        try
        {
            var receipt = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Create);
            Assert.IsFalse(receipt.IsError, receipt.Message + receipt.Exception);
            Assert.IsTrue(receipt.Result.Exists && receipt.Result.SchemaChanged);
            Assert.AreEqual("StoredOwner", receipt.Result.Specification.Scope);
            Assert.AreEqual("CreatedByAvatarId", receipt.Result.Specification.Bindings[0].StorageName);
            Assert.AreEqual(typeof(Guid), receipt.Result.Specification.Bindings[0].ValueType);
            Assert.IsTrue(await Save(first, "first-owner-save"));
            Assert.IsTrue(await Save(other, "second-owner-same-key-save"));
            Assert.IsFalse(await Save(duplicate, "same-owner-duplicate-refused"));
        }
        finally
        {
            var dropped = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Drop);
            Assert.IsFalse(dropped.IsError, dropped.Message + dropped.Exception);
            Assert.IsFalse(dropped.Result.Exists);
        }

        Assert.IsTrue(await Save(duplicate, "same-owner-save-after-drop"));
        return new NativeFixtureJourneyProof(4, 3, new Dictionary<string, bool>
        {
            ["trustedSchemaAdmission"] = true, ["exactStoredOwnerKey"] = true,
            ["sameOwnerConflictsAndDifferentOwnersShareValue"] = true, ["ownedIndexDroppedBeforeRetry"] = true
        });
    }
}
