using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    public class ContractUniqueBaseHolon : Holon { public string? Code { get; set; } }
    public sealed class ContractUniqueInvoiceHolon : ContractUniqueBaseHolon { }
    public sealed class ContractUniqueOrderHolon : ContractUniqueBaseHolon { }

    private static CosmicModelBuilder ContractUniqueModel(bool owner)
    {
        var builder = new CosmicModelBuilder();
        foreach (var configure in new Action<CosmicModelBuilder>[]
        {
            b => b.Entity<ContractUniqueBaseHolon>().Property(row => row.Code).HasMetadataKey("contract_unique_code"),
            b => b.Entity<ContractUniqueInvoiceHolon>().Property(row => row.Code).HasMetadataKey("contract_unique_code"),
            b => b.Entity<ContractUniqueOrderHolon>().Property(row => row.Code).HasMetadataKey("contract_unique_code"),
        }) configure(builder);
        builder.Entity<ContractUniqueBaseHolon>().HasDiscriminator("contract_unique_kind")
            .HasValue<ContractUniqueBaseHolon>("base").HasValue<ContractUniqueInvoiceHolon>("invoice")
            .HasValue<ContractUniqueOrderHolon>("order");
        var entity = builder.Entity<ContractUniqueBaseHolon>();
        if (owner)
            entity.HasOwnerContractUniqueIndex("owner_contract_code", CosmicNativeUniqueIndexPolicy.NativeStoredDomainIgnoreMissingAndNull, row => row.Code);
        else
            entity.HasContractUniqueIndex("contract_code", CosmicNativeUniqueIndexPolicy.NativeStoredDomainIgnoreMissingAndNull, row => row.Code);
        return builder;
    }

    [TestMethod]
    public void ContractUniqueIndexRequiresDiscriminatorHierarchyAndPolicy()
    {
        var plain = new CosmicModelBuilder();
        plain.Entity<UniqueIndexHolon>().Property(row => row.Label).HasMetadataKey("contract_plain_label");
        plain.Entity<UniqueIndexHolon>().HasContractUniqueIndex("plain", CosmicNativeUniqueIndexPolicy.NativeStoredDomainIgnoreMissingAndNull, row => row.Label);
        Assert.IsTrue(plain.Build().IsError, "A contract outside a discriminator hierarchy has no stored contract identity and must be refused.");
        Assert.ThrowsException<ArgumentException>(() => new CosmicModelBuilder().Entity<UniqueIndexHolon>()
            .HasContractUniqueIndex("logical", CosmicNativeUniqueIndexPolicy.FullLogicalQueryValues, row => row.Label));
        foreach (var owner in new[] { false, true })
        {
            var built = ContractUniqueModel(owner).Build();
            Assert.IsFalse(built.IsError, built.Message + built.Exception);
            var index = built.Result.Indexes.Single();
            Assert.IsTrue(index.ContractScoped);
            Assert.AreEqual(owner ? "StoredOwnerContract" : "StoredContract", index.Scope);
            Assert.AreEqual("contract_unique_kind", index.Bindings[0].StorageName);
            Assert.IsTrue(index.Bindings[0].IsMetadata);
            Assert.AreEqual("contract_unique_code", index.Bindings[1].StorageName);
            Assert.IsFalse(index.FullLogicalUniqueCoverage);
        }
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task NativeContractUniqueIndexAdmitsOtherContractsAndRejectsSameContract(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyContractUniqueIndex,
            nativeJourneySuffix: "-contract-unique-index-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyContractUniqueIndex(IOASISStorageProvider provider,
        List<Guid> owned, Dictionary<string, long> timings)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var adapter = (ICosmicQueryStorageProvider)provider;
        var native = (ICosmicNativeIndexSchemaProvider)provider;
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
        } };
        var providers = new ProviderManager(null, dna)
        {
            IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false
        };
        var manager = new HolonManager(provider, dna, providers);
        var evidence = new Dictionary<string, bool>();
        var writes = 0;

        foreach (var ownerScoped in new[] { false, true })
        {
            var built = ContractUniqueModel(ownerScoped).Build();
            Assert.IsFalse(built.IsError, built.Message + built.Exception);
            var model = built.Result;
            var declaration = model.Indexes.Single();
            var phase = ownerScoped ? "owner-contract" : "contract";
            var denied = await new CosmicNativeIndexOperator(model, native, new IndexHostAdmission(false))
                .ExecuteAsync(declaration, CosmicNativeIndexOperation.Create);
            Assert.AreEqual("COSMIC_MODEL_INDEX_OPERATOR_REQUIRED", denied.ErrorCode);
            var operation = new CosmicNativeIndexOperator(model, native, new IndexHostAdmission(true));
            var before = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Inspect);
            Assert.IsFalse(before.IsError, before.Message + before.Exception);
            Assert.IsFalse(before.Result.Exists);
            var code = "code_" + Guid.NewGuid().ToString("N");
            var firstOwner = Guid.NewGuid();
            var secondOwner = Guid.NewGuid();

            T Record<T>(Guid actor) where T : ContractUniqueBaseHolon, new()
            {
                var id = Guid.NewGuid();
                owned.Add(id);
                return new T
                {
                    Id = id, Name = id.ToString("D"), CreatedByAvatarId = actor, Code = code,
                    IsNewHolon = true, IsPublic = false, IsActive = true, Version = 1, VersionId = Guid.NewGuid()
                };
            }

            async Task<bool> Save(ContractUniqueBaseHolon row, string step)
            {
                var access = CosmicQueryReadAccess.OwnerOrPublic(row.CreatedByAvatarId);
                Assert.IsFalse(access.IsError, access.Message);
                var opened = CosmicSession.Create(manager, adapter, access.Result, model);
                Assert.IsFalse(opened.IsError, opened.Message + opened.Exception);
                using var writer = opened.Result;
                var staged = writer.Add(row);
                Assert.IsFalse(staged.IsError, staged.Message + staged.Exception);
                var clock = Stopwatch.StartNew();
                var result = await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
                timings.Add(phase + "-" + step, clock.ElapsedMilliseconds);
                if (result.IsError)
                {
                    Assert.IsFalse(result.IsSaved);
                    return false;
                }
                Assert.IsTrue(result.IsSaved);
                writes++;
                return true;
            }

            async Task<int> Count(Guid actor)
            {
                var access = CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
                using var reader = CosmicSession.Create(manager, adapter, access, model).Result;
                var root = reader.Query<ContractUniqueBaseHolon>();
                Assert.IsFalse(root.IsError, root.Message);
                var query = root.Result.Where(row => row.Code == code);
                Assert.IsFalse(query.IsError, query.Message);
                var rows = await reader.ReadAsync(query.Result, trackResults: false);
                Assert.IsFalse(rows.IsError, rows.Message + rows.Exception);
                return rows.Result.Count;
            }

            var invoice = Record<ContractUniqueInvoiceHolon>(firstOwner);
            var order = Record<ContractUniqueOrderHolon>(firstOwner);
            // Contract scope ignores owners, so its duplicate uses a third owner: still refused, and once saved after
            // the drop it cannot collide with the later owner+contract index built over the same store.
            var duplicate = Record<ContractUniqueInvoiceHolon>(ownerScoped ? firstOwner : Guid.NewGuid());
            var otherOwner = Record<ContractUniqueInvoiceHolon>(secondOwner);
            try
            {
                var receipt = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Create);
                Assert.IsFalse(receipt.IsError, receipt.Message + receipt.Exception);
                Assert.IsTrue(receipt.Result.Exists && receipt.Result.SchemaChanged && receipt.Result.Specification.IsUnique);
                Assert.AreEqual(ownerScoped ? "StoredOwnerContract" : "StoredContract", receipt.Result.Specification.Scope);
                var bindings = receipt.Result.Specification.Bindings;
                Assert.AreEqual(ownerScoped ? "CreatedByAvatarId" : "contract_unique_kind", bindings[0].StorageName);
                Assert.IsTrue(await Save(invoice, "invoice-save"));
                Assert.IsTrue(await Save(order, "other-contract-same-value-save"));
                Assert.IsFalse(await Save(duplicate, "same-contract-duplicate-refused"));
                Assert.AreEqual(ownerScoped, await Save(otherOwner, "other-owner-same-contract"),
                    ownerScoped ? "Owner+contract scope admits another owner." : "Contract scope refuses another owner in the same contract.");
                Assert.AreEqual(2, await Count(firstOwner), "The refused duplicate left no row.");
                Assert.AreEqual(0, await Count(Guid.NewGuid()), "Foreign readers see none of the private rows.");
            }
            finally
            {
                var current = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Inspect);
                Assert.IsFalse(current.IsError, current.Message + current.Exception);
                if (current.Result.Exists)
                {
                    var dropped = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Drop);
                    Assert.IsFalse(dropped.IsError, dropped.Message + dropped.Exception);
                    Assert.IsFalse(dropped.Result.Exists);
                }
                var after = await operation.ExecuteAsync(declaration, CosmicNativeIndexOperation.Inspect);
                Assert.IsFalse(after.IsError, after.Message + after.Exception);
                Assert.IsFalse(after.Result.Exists);
            }
            Assert.IsTrue(await Save(duplicate, "same-contract-save-after-drop"));
            evidence[phase + "OtherContractSharesValue"] = true;
            evidence[phase + "SameContractDuplicateRefused"] = true;
            evidence[phase + (ownerScoped ? "OtherOwnerAdmitted" : "OtherOwnerRefused")] = true;
            evidence[phase + "ExactIndexDroppedBeforeRetry"] = true;
        }
        evidence["trustedSchemaAdmission"] = true;
        evidence["nonHierarchyContractRefused"] = true;
        evidence["logicalFullCoverageNotClaimed"] = true;
        return new NativeFixtureJourneyProof(10, writes, evidence);
    }
}
