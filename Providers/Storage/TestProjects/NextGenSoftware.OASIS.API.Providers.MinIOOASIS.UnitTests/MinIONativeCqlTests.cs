using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS.UnitTests;

/// <summary>MinIO native CQL entry point, constructor validation and soft-delete facade against the controlled S3
/// client (a real in-process S3 wire implementation, no network). Signed: Tess (Claude).</summary>
[TestClass]
public class MinIONativeCqlTests
{
    private const ProviderType MinIo = ProviderType.MinIOOASIS;
    private static readonly Guid Actor = Guid.NewGuid();

    private static MinIOOASIS Create(ControlledS3Client client) => new(client, "synthetic", () => new byte[32]);

    private static CosmicQueryPlan<Holon> Plan(MinIOOASIS provider, Guid[] catalogue, Func<CosmicQuery<Holon>, OASISResult<CosmicQuery<Holon>>>? shape = null,
        ProviderType target = MinIo)
    {
        var first = catalogue[0];
        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(target).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Actor, target, catalogue).Result).Result
            .Where(h => h.Id == first);
        Assert.IsFalse(query.IsError, query.Message);
        var shaped = shape == null ? query : shape(query.Result);
        Assert.IsFalse(shaped.IsError, shaped.Message);
        var planned = CosmicQueryPlanner.Plan(shaped.Result, target, new[] { new CosmicQueryTarget(target, provider.QueryCapabilities) });
        Assert.IsFalse(planned.IsError, planned.Message);
        return planned.Result;
    }

    [TestMethod]
    public void TheProviderReportsMinIoAndTheBoundedIdentityCapabilities()
    {
        using var client = new ControlledS3Client();
        using var provider = Create(client);
        Assert.AreEqual(MinIo, provider.QueryProviderType);
        Assert.AreSame(NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.BoundedIdentityCqlCompiler.Capabilities, provider.QueryCapabilities);
        Assert.AreEqual("1.0.0", provider.GetProviderVersion());
    }

    [TestMethod]
    public async Task APublicRecordIsFoundByIdentityAndAMissingOneIsSimplyAbsent()
    {
        using var client = new ControlledS3Client();
        using var provider = Create(client);
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var id = Guid.NewGuid();
        var saved = await provider.SaveHolonAsync(new Holon { Id = id, Name = "cql-minio", IsPublic = true });
        Assert.IsFalse(saved.IsError, saved.Message);

        var found = await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { id }));
        Assert.IsFalse(found.IsError, found.Message);
        Assert.AreEqual(1, found.Result.Count);
        Assert.AreEqual(id, found.Result[0].Id);

        var missing = await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { Guid.NewGuid() }));
        Assert.IsFalse(missing.IsError, missing.Message);
        Assert.AreEqual(0, missing.Result.Count);

        var skipped = await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { id }, q => q.Skip(1)));
        Assert.IsFalse(skipped.IsError, skipped.Message);
        Assert.AreEqual(0, skipped.Result.Count);
    }

    [TestMethod]
    public async Task ASoftDeletedRecordIsNotReturned()
    {
        using var client = new ControlledS3Client();
        using var provider = Create(client);
        await provider.ActivateProviderAsync();
        var id = Guid.NewGuid();
        await provider.SaveHolonAsync(new Holon { Id = id, Name = "gone", IsPublic = true });
        var deleted = await provider.DeleteHolonSoftAsync(id);
        Assert.IsFalse(deleted.IsError, deleted.Message);
        Assert.IsTrue(deleted.Result);
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { id }));
        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(0, result.Result.Count);
    }

    [TestMethod]
    public async Task AllDeleteFacadesAcknowledgeOneSelectedRecord()
    {
        using var client = new ControlledS3Client();
        using var provider = Create(client);
        await provider.ActivateProviderAsync();
        var a = new Holon { Id = Guid.NewGuid(), Name = "a", IsPublic = true };
        var b = new Holon { Id = Guid.NewGuid(), Name = "b", IsPublic = true };
        var c = new Holon { Id = Guid.NewGuid(), Name = "c", IsPublic = true };
        foreach (var h in new[] { a, b, c }) Assert.IsFalse((await provider.SaveHolonAsync(h)).IsError);
        Assert.IsTrue(provider.DeleteHolonSoft(a.Id).Result);
        var byKey = provider.DeleteHolonSoft(b.Id.ToString("D"), false);
        Assert.IsFalse(byKey.IsError, byKey.Message);
        var byKeyAsync = await provider.DeleteHolonSoftAsync(c.Id.ToString("D"));
        Assert.IsFalse(byKeyAsync.IsError, byKeyAsync.Message);
        var hard = await provider.DeleteHolonAsync(Guid.NewGuid());
        Assert.IsNotNull(hard);
    }

    [TestMethod]
    public async Task GuardsRefuseWrongTargetsBudgetsAndAnInactiveProvider()
    {
        using var client = new ControlledS3Client();
        using var provider = Create(client);
        var id = Guid.NewGuid();
        var inactive = await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { id }));
        Assert.AreEqual("CQL_PROVIDER_INACTIVE", inactive.ErrorCode);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", (await provider.ExecuteCosmicQueryAsync<Holon>(null!)).ErrorCode);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE",
            (await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { id }, null, ProviderType.SupabaseOASIS))).ErrorCode);
        foreach (var budget in new[] { 0, 10001 })
            Assert.AreEqual("CQL_QUERY_LIMIT", (await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { id }), budget)).ErrorCode);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.AreEqual("CQL_QUERY_CANCELLED", (await provider.ExecuteCosmicQueryAsync(Plan(provider, new[] { id }), 100, cancelled.Token)).ErrorCode);
    }

    [TestMethod]
    public void TheClientConstructorRefusesIncompleteOrMismatchedSettings()
    {
        Func<byte[]> key = () => new byte[32];
        Assert.ThrowsException<ArgumentNullException>(() => new MinIOOASIS("http://h:9000", null!, "s", key));
        Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS("http://h:9000", "", "s", key));
        Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS("http://h:9000", "a", " ", key));
        Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS("http://h:9000", "a", "s", key, ""));
        Assert.ThrowsException<ArgumentNullException>(() => new MinIOOASIS("http://h:9000", "a", "s", (Func<byte[]>)null!));
        foreach (var bad in new[] { "", "not a url", "ftp://h:9000", "http://u:p@h:9000", "http://h:9000/?q=1", "http://h:9000/#f" })
            Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS(bad, "a", "s", key), bad);
        Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS("https://h:9000", "a", "s", key, "oasis", false));
        Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS("http://h:9000", "a", "s", key, "oasis", true));
        using var plain = new MinIOOASIS("http://h:9000", "a", "s", key);
        using var tls = new MinIOOASIS("https://h:9000", "a", "s", key, "oasis", true);
        Assert.AreEqual("MinIOOASIS", tls.ProviderName);
    }
}
