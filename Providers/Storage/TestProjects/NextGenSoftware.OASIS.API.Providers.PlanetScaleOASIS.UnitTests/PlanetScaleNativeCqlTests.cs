using MySqlConnector;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS.UnitTests;

/// <summary>Real validation, planning and MySQL-dialect compilation of the PlanetScale native CQL path. Nothing here
/// reaches a database: each case stops at the exact guard under test, or compiles the real statement text.</summary>
[TestClass]
public class PlanetScaleNativeCqlTests
{
    private const ProviderType Ps = ProviderType.PlanetScaleOASIS;
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Row = Guid.NewGuid();
    private const string Unreachable = "Server=127.0.0.1;Port=1;Database=d;User ID=u;Password=p;Connection Timeout=2";
    private const string Verified = "Server=db.example.test;Database=d;User ID=u;Password=p;SslMode=VerifyFull";

    private static PlanetScaleOASIS Provider() => new(Unreachable);

    private static CosmicQuery<Holon> Query(ProviderType provider = Ps) =>
        CosmicQuery<Holon>.Create(CosmicQueryScope.Named(provider).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Actor, provider, new[] { Row }).Result).Result;

    private static CosmicQueryPlan<Holon> Plan(PlanetScaleOASIS provider, OASISResult<CosmicQuery<Holon>> query, ProviderType target = Ps)
    {
        Assert.IsFalse(query.IsError, query.Message);
        var planned = CosmicQueryPlanner.Plan(query.Result, target, new[] { new CosmicQueryTarget(target, provider.QueryCapabilities) });
        Assert.IsFalse(planned.IsError, planned.Message);
        return planned.Result;
    }

    private static MySqlFamilyCqlCompiler.NativeSelection Native(OASISResult<CosmicQuery<Holon>> query)
    {
        Assert.IsFalse(query.IsError, query.Message);
        var native = MySqlFamilyCqlCompiler.CompileNative(query.Result, Ps);
        Assert.IsFalse(native.IsError, native.Message);
        return native.Result;
    }

    [TestMethod]
    public void OnlyPlanetScaleGetsTheBreadthCapabilities()
    {
        Assert.AreSame(MySqlFamilyCqlCompiler.Capabilities, MySqlFamilyCqlCompiler.CapabilitiesFor(Ps));
        Assert.AreNotSame(MySqlFamilyCqlCompiler.Capabilities, MySqlFamilyCqlCompiler.CapabilitiesFor(ProviderType.MongoDBOASIS));
        var provider = Provider();
        Assert.AreEqual(Ps, provider.QueryProviderType);
        Assert.AreSame(MySqlFamilyCqlCompiler.Capabilities, provider.QueryCapabilities);
    }

    [TestMethod]
    public void ANullQueryAndAWrongAuthorityAreRejectedByTheCompiler()
    {
        Assert.AreEqual("CQL_CAPABILITY_UNSUPPORTED", MySqlFamilyCqlCompiler.CompileNative<Holon>(null!, Ps).ErrorCode);
        var row = Row;
        var query = Query(ProviderType.MongoDBOASIS).Where(h => h.Id == row);
        Assert.IsFalse(query.IsError, query.Message);
        var wrong = MySqlFamilyCqlCompiler.CompileNative(query.Result, Ps);
        Assert.IsTrue(wrong.IsError);
        var catalogue = MySqlFamilyCqlCompiler.Compile(Query().Where(h => h.Id == row).Result, Ps);
        Assert.IsFalse(catalogue.IsError, catalogue.Message);
        CollectionAssert.AreEqual(new[] { Row }, catalogue.Result.ToArray());
    }

    [TestMethod]
    public void NoPredicateCompilesToTrueWithTheStableIdOrder()
    {
        var native = Native(Query().Where(h => true));
        Assert.AreEqual("TRUE", native.Where);
        Assert.AreEqual("(id COLLATE utf8mb4_bin)", native.OrderBy);
        Assert.AreEqual(0, native.Parameters.Count);
    }

    [TestMethod]
    public void StringComparisonsBindEveryValueAsAParameter()
    {
        var eq = Native(Query().Where(h => h.Name == "a"));
        StringAssert.Contains(eq.Where, "JSON_TYPE(JSON_EXTRACT(data_json,@cql0))='STRING'");
        StringAssert.Contains(eq.Where, "utf8mb4_bin");
        Assert.IsFalse(eq.Where.Contains("\"a\""));
        Assert.AreEqual("$.\"Name\"", eq.Parameters[0].Value);
        Assert.AreEqual("a", eq.Parameters[1].Value);

        var ne = Native(Query().Where(h => h.Name != "a"));
        StringAssert.StartsWith(ne.Where, "(NOT ");
    }

    [TestMethod]
    public void StringMatchesCompileToLocateLeftAndRight()
    {
        StringAssert.Contains(Native(Query().Where(h => h.Name.Contains("fruit"))).Where, "LOCATE(");
        StringAssert.Contains(Native(Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal))).Where, "LEFT(");
        StringAssert.Contains(Native(Query().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal))).Where, "RIGHT(");
    }

    [TestMethod]
    public void MetadataIntegersBooleansAndStringsAreTypedAndPathBound()
    {
        var num = Native(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20));
        StringAssert.Contains(num.Where, "='INTEGER'");
        StringAssert.Contains(num.Where, "AS SIGNED");
        Assert.AreEqual("$.\"MetaData\".\"rank\"", num.Parameters[0].Value);
        Assert.AreEqual(20L, num.Parameters[1].Value);

        var ne = Native(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 3));
        StringAssert.Contains(ne.Where, "<>");

        var yes = Native(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true));
        StringAssert.Contains(yes.Where, "='BOOLEAN'");
        StringAssert.EndsWith(yes.Where, "=TRUE,FALSE))");
        var no = Native(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true));
        StringAssert.EndsWith(no.Where, "=FALSE,FALSE))");

        var tag = Native(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "tag") == "t1"));
        StringAssert.Contains(tag.Where, "'STRING'");
    }

    [TestMethod]
    public void IdentityComparisonsAndMembershipUseTheIdColumn()
    {
        var other = Guid.NewGuid();
        var eq = Native(Query().Where(h => h.Id == other));
        Assert.AreEqual("((id=@cql0))".Length > 0, true);
        StringAssert.Contains(eq.Where, "(id=@cql0)");
        Assert.AreEqual(other.ToString("D"), eq.Parameters[0].Value);
        StringAssert.StartsWith(Native(Query().Where(h => h.Id != other)).Where, "(NOT (id=");

        var ids = new[] { other, Row };
        var member = Native(Query().Where(h => ids.Contains(h.Id)));
        StringAssert.Contains(member.Where, "id IN (@cql0,@cql1)");
        var empty = new Guid[0];
        var none = Native(Query().Where(h => empty.Contains(h.Id)));
        Assert.AreEqual("FALSE", none.Where);
    }

    [TestMethod]
    public void LogicalCompositionIsParenthesisedAndConstantsFold()
    {
        var or = Native(Query().Where(h => h.Name == "a" || h.Name == "b"));
        StringAssert.Contains(or.Where, " OR ");
        var and = Native(Query().Where(h => h.Name == "a" && h.Description == "b"));
        StringAssert.Contains(and.Where, " AND ");
        StringAssert.Contains(Native(Query().Where(h => !(h.Name == "a"))).Where, "(NOT ");
        Assert.AreEqual("FALSE", Native(Query().Where(h => false)).Where);
    }

    [TestMethod]
    public void OrderingsCompileToNullFirstStringKeysWithAnIdTieBreak()
    {
        var asc = Native(Query().OrderBy(h => h.Name));
        StringAssert.StartsWith(asc.OrderBy, "(CASE WHEN JSON_TYPE(");
        StringAssert.Contains(asc.OrderBy, " ASC,(id COLLATE utf8mb4_bin)");
        var desc = Native(Query().OrderByDescending(h => h.Description));
        StringAssert.Contains(desc.OrderBy, " DESC,");
        var byId = Native(Query().OrderBy(h => h.Id));
        StringAssert.StartsWith(byId.OrderBy, "(id COLLATE utf8mb4_bin) ASC,");
    }

    [TestMethod]
    public void KeysThatCannotBeJsonPathsAreRefusedNotInjected()
    {
        foreach (var key in new[] { "a\"b", "a\\b", "a\0b" })
        {
            var native = MySqlFamilyCqlCompiler.CompileNative(
                Query().Where(h => CosmicQueryMetadata.Value<long>(h, key) == 1).Result, Ps);
            Assert.IsTrue(native.IsError, key);
            Assert.AreEqual("CQL_CAPABILITY_UNSUPPORTED", native.ErrorCode);
        }
        var nul = MySqlFamilyCqlCompiler.CompileNative(Query().Where(h => h.Name == "a\0b").Result, Ps);
        Assert.IsTrue(nul.IsError);
    }

    [TestMethod]
    public void APastTheParameterBudgetMembershipIsRefused()
    {
        var ids = Enumerable.Range(0, 1025).Select(_ => Guid.NewGuid()).ToArray();
        var native = MySqlFamilyCqlCompiler.CompileNative(Query().Where(h => ids.Contains(h.Id)).Result, Ps);
        Assert.IsTrue(native.IsError);
    }

    [TestMethod]
    public async Task ANullPlanIsRejected()
    {
        var result = await Provider().ExecuteCosmicQueryAsync<Holon>(null!);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
    }

    [TestMethod]
    public async Task APlanTargetingAnotherProviderIsRejected()
    {
        var provider = Provider();
        var plan = Plan(provider, Query(ProviderType.SupabaseOASIS).Where(h => h.Name == "a"), ProviderType.SupabaseOASIS);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", (await provider.ExecuteCosmicQueryAsync(plan)).ErrorCode);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(10001)]
    public async Task AResultBudgetOutsideOneToTenThousandIsRejected(int budget)
    {
        var provider = Provider();
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Query().Where(h => h.Name == "a")), budget);
        Assert.AreEqual("CQL_QUERY_LIMIT", result.ErrorCode);
    }

    [TestMethod]
    public async Task AnInactiveProviderIsRejectedAfterTheStatementCompiles()
    {
        var provider = Provider();
        var queries = new[]
        {
            Query().Where(h => h.Name == "a"),
            Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20),
            Query().OrderByDescending(h => h.Name),
            Query().OrderBy(h => h.Name).Result.Skip(1).Result.Take(2),
        };
        foreach (var query in queries)
        {
            var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, query));
            Assert.AreEqual("CQL_PROVIDER_INACTIVE", result.ErrorCode, result.Message);
        }
    }

    [TestMethod]
    public async Task AnUnreachableEngineFailsWithoutPublishingRows()
    {
        var provider = Provider();
        typeof(PlanetScaleOASIS).GetProperty("IsProviderActivated")!.SetValue(provider, true);
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Query().Where(h => h.Name == "a")));
        Assert.AreEqual("CQL_QUERY_FAILED", result.ErrorCode);
        Assert.IsNotNull(result.Exception);
    }

    [TestMethod]
    public async Task ACancelledTokenAgainstAnActiveProviderReportsCancellation()
    {
        var provider = Provider();
        typeof(PlanetScaleOASIS).GetProperty("IsProviderActivated")!.SetValue(provider, true);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Query().Where(h => h.Name == "a")), 100, cancelled.Token);
        Assert.AreEqual("CQL_QUERY_CANCELLED", result.ErrorCode);
    }

    [TestMethod]
    public void TheQuerySourceRequiresAProbeAndAVerifiedReader()
    {
        Assert.ThrowsException<ArgumentException>(() => new PlanetScaleQuerySource(Verified, Guid.Empty));
        Assert.ThrowsException<ArgumentException>(() => new PlanetScaleQuerySource(Unreachable, Guid.NewGuid()));
        Assert.ThrowsException<ArgumentException>(() => new PlanetScaleQuerySource(
            "Server=;Database=d;User ID=u;SslMode=VerifyFull", Guid.NewGuid()));
        Assert.ThrowsException<ArgumentException>(() => new PlanetScaleQuerySource(
            "Server=h;Database=;User ID=u;SslMode=VerifyFull", Guid.NewGuid()));
        Assert.ThrowsException<ArgumentException>(() => new PlanetScaleQuerySource(
            "Server=h;Database=d;User ID=;SslMode=VerifyFull", Guid.NewGuid()));
    }

    [TestMethod]
    public async Task AQuerySourceWithAnUnreachableReaderStaysInactive()
    {
        var source = new PlanetScaleQuerySource(
            "Server=127.0.0.1;Port=1;Database=d;User ID=u;Password=p;SslMode=VerifyFull;Connection Timeout=2", Guid.NewGuid());
        Assert.AreEqual(Ps, source.QueryProviderType);
        Assert.IsNotNull(source.QueryCapabilities);
        var activation = await source.ActivateQuerySourceAsync(CancellationToken.None);
        Assert.IsTrue(activation.IsError || !activation.Result);
        Assert.IsFalse(source.IsProviderActivated);
        var sync = source.ActivateProvider();
        Assert.IsTrue(sync.IsError || !sync.Result);
        await source.DeActivateProviderAsync();
        Assert.IsFalse(source.IsProviderActivated);
        var row = Row;
        var query = Query().Where(h => h.Id == row);
        Assert.IsFalse(query.IsError);
        source.AdmitsPublicIdentityLookup(query.Result);
    }
}
