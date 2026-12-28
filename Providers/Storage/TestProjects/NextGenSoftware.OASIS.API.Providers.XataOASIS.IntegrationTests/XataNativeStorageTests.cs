using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.TestSupport;
using Provider = global::NextGenSoftware.OASIS.API.Providers.XataOASIS.XataOASIS;

namespace NextGenSoftware.OASIS.API.Providers.XataOASIS.IntegrationTests;

/// <summary>Storage and native CQL against a real Xata PostgreSQL (a hosted branch, or Xata's engine image in CI).</summary>
[TestClass, DoNotParallelize]
public sealed class XataNativeStorageTests
{
    private static string Connection => Environment.GetEnvironmentVariable("XATA_CONNECTION_STRING") is { Length: > 0 } value
        ? value : throw new InvalidOperationException("XATA_CONNECTION_STRING is required.");

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CoreStorageSuiteAgainstXata(bool sync)
    {
        var report = await CoreStorageConformance.RunAsync(new Provider(Connection), "XataOASIS", "native", sync,
            _ => Task.CompletedTask, expectedDefaultDeletion: "absent");
        Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}");
    }

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task NativeCqlReturnsSavedPublicHolons()
        => await NativeStorageCqlConformance.RunAsync(new Provider(Connection), Console.Out, CancellationToken.None);

    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task ComparisonsTypedMetadataAndOrderingAreNativeSql()
    {
        var provider = new Provider(Connection);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        var actor = Guid.NewGuid();
        var names = new[] { "Apple", "Banana", "Cherry" };
        var ids = new Guid[names.Length];
        try
        {
            for (var index = 0; index < names.Length; index++)
            {
                ids[index] = Guid.NewGuid();
                var saved = await provider.SaveHolonAsync(new Holon
                {
                    Id = ids[index], Name = names[index], CreatedByAvatarId = actor, IsNewHolon = true,
                    MetaData = new Dictionary<string, object> { ["rank"] = (long)(index * 10) }
                }, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
            }

            CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.XataOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.XataOASIS, ids).Result).Result;
            async Task<string[]> Run(OASISResult<CosmicQuery<Holon>> query)
            {
                Assert.IsFalse(query.IsError, query.Message);
                var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.XataOASIS,
                    new[] { new CosmicQueryTarget(ProviderType.XataOASIS, provider.QueryCapabilities) });
                Assert.IsFalse(planned.IsError, planned.Message);
                var loaded = await provider.ExecuteCosmicQueryAsync(planned.Result);
                Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
                return loaded.Result.Select(holon => holon.Name).ToArray();
            }

            CollectionAssert.AreEquivalent(new[] { "Banana", "Cherry" }, await Run(Query().Where(h => h.Name != "Apple")));
            CollectionAssert.AreEquivalent(new[] { "Cherry" },
                await Run(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20)));
            CollectionAssert.AreEqual(new[] { "Cherry", "Banana", "Apple" }, await Run(Query().OrderByDescending(h => h.Name)));
        }
        finally
        {
            foreach (var id in ids.Where(id => id != Guid.Empty))
                await provider.DeleteHolonAsync(id);
            await provider.DeActivateProviderAsync();
        }
    }
}
