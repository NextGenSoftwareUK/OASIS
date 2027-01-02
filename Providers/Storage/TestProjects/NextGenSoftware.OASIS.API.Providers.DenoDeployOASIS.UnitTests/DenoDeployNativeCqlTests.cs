using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.UnitTests;

/// <summary>Native CQL entry point, native-import connection validation and the owned Deno KV query source. Nothing here
/// reaches a service: each case stops at the guard under test. Signed: Tess (Claude).</summary>
[TestClass]
public class DenoDeployNativeCqlTests
{
    private const ProviderType Deno = ProviderType.DenoDeployOASIS;
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Row = Guid.NewGuid();
    private static readonly string Token = new('a', 64);

    private static DenoDeployOASIS Provider() => new("tok", "db");

    private static CosmicQueryPlan<Holon> IdPlan(DenoDeployOASIS provider, ProviderType target = Deno)
    {
        var row = Row;
        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(target).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Actor, target, new[] { Row }).Result).Result
            .Where(h => h.Id == row);
        Assert.IsFalse(query.IsError, query.Message);
        var planned = CosmicQueryPlanner.Plan(query.Result, target, new[] { new CosmicQueryTarget(target, provider.QueryCapabilities) });
        Assert.IsFalse(planned.IsError, planned.Message);
        return planned.Result;
    }

    private static NativeConnection Connection(string url = "https://kv.example.test/connect", string token = "tok", string prefixes = "orders,users") =>
        new() { ["connectUrl"] = url, ["accessToken"] = token, ["prefixes"] = prefixes };

    [TestMethod]
    public void TheProviderReportsDenoAndTheBoundedIdentityCapabilities()
    {
        var provider = Provider();
        Assert.AreEqual(Deno, provider.QueryProviderType);
        Assert.AreSame(NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.BoundedIdentityCqlCompiler.Capabilities, provider.QueryCapabilities);
        Assert.AreEqual(Deno, provider.NativeDataProviderType);
    }

    [TestMethod]
    public async Task AnInactiveProviderRefusesAnIdentityQuery()
    {
        var provider = Provider();
        var result = await provider.ExecuteCosmicQueryAsync(IdPlan(provider));
        Assert.IsTrue(result.IsError);
        Assert.IsNotNull(result.ErrorCode);
    }

    [TestMethod]
    public async Task APlanForAnotherProviderAndABadBudgetAreRefused()
    {
        var provider = Provider();
        var other = await provider.ExecuteCosmicQueryAsync(IdPlan(provider, ProviderType.SupabaseOASIS));
        Assert.IsTrue(other.IsError);
        var budget = await provider.ExecuteCosmicQueryAsync(IdPlan(provider), 0);
        Assert.IsTrue(budget.IsError);
    }

    [TestMethod]
    public void TheNativeConnectionIsDescribedByItsEndpointOnly()
    {
        var provider = Provider();
        var connection = Connection();
        Assert.AreEqual("https://kv.example.test/connect", provider.DescribeNativeConnection(connection));
        Assert.AreEqual("https://kv.example.test/connect", provider.DescribeVirtualQueryConnection(connection));
    }

    [TestMethod]
    public void ADescriptionOfAnInvalidConnectionIsRefused()
    {
        var provider = Provider();
        Assert.ThrowsException<NativeConnectionRefusedException>(() => provider.DescribeNativeConnection(null));
        foreach (var bad in BadConnections())
            Assert.ThrowsException<NativeConnectionRefusedException>(() => provider.DescribeNativeConnection(bad));
    }

    private static IEnumerable<NativeConnection> BadConnections()
    {
        yield return new NativeConnection { ["connectUrl"] = "https://kv.example.test", ["accessToken"] = "t" };
        var extra = Connection(); extra["unknown"] = "x"; yield return extra;
        yield return Connection(url: "not a url");
        yield return Connection(url: "http://kv.example.test/connect");
        yield return Connection(url: "https://user:pw@kv.example.test/connect");
        yield return Connection(url: "https://kv.example.test/connect?x=1");
        yield return Connection(url: "https://kv.example.test/connect#frag");
        yield return Connection(prefixes: "orders,,users");
        yield return Connection(prefixes: "avatar:x");
        yield return Connection(prefixes: "oas");
        yield return Connection(prefixes: "bad\u0001prefix");
        yield return Connection(prefixes: new string('p', 257));
        yield return Connection(prefixes: string.Join(",", Enumerable.Range(0, 33).Select(i => "p" + i)));
        yield return Connection(token: "has space");
        yield return Connection(token: new string('t', 4097));
    }

    [TestMethod]
    public async Task EveryNativeReadRefusesAnInvalidConnectionBeforeAnyRequest()
    {
        var provider = Provider();
        foreach (var bad in BadConnections())
        {
            var list = await provider.ListNativeDataSourcesAsync(bad);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", list.ErrorCode);
            var page = await provider.ReadNativeRecordsAsync("orders", null, 10, bad);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", page.ErrorCode);
        }
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await provider.ListNativeDataSourcesAsync(null)).ErrorCode);
    }

    [TestMethod]
    public async Task AnUnlistedSourceOrBadPageSizeIsAReadFailure()
    {
        var provider = Provider();
        foreach (var (source, size, token) in new[] { ("other", 10, (string?)null), ("orders", 0, null), ("orders", 10, new string('x', 4097)) })
        {
            var result = await provider.ReadNativeRecordsAsync(source, token, size, Connection());
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", result.ErrorCode);
        }
    }

    [TestMethod]
    public async Task AValidButUnreachableEndpointFailsWithoutLeakingTheToken()
    {
        var provider = Provider();
        var connection = Connection(url: "https://127.0.0.1:1/connect", token: "super-secret-token");
        var result = await provider.ListNativeDataSourcesAsync(connection);
        Assert.IsTrue(result.IsError);
        Assert.IsFalse((result.Message ?? "").Contains("super-secret-token"));
    }

    [TestMethod]
    public async Task NativeQueriesRejectMalformedPredicatesAndRefuseBadConnections()
    {
        var provider = Provider();
        var none = await provider.QueryNativeRecordsAsync("orders", new List<KeyValuePair<string, object>>(), new[] { "f" }, 10, Connection());
        Assert.AreEqual("NATIVE_QUERY_INVALID", none.ErrorCode);
        var refused = await provider.QueryNativeRecordsAsync("orders", "field", "value", new[] { "f" }, 10, new NativeConnection());
        Assert.IsTrue(refused.IsError);
    }

    [TestMethod]
    public void TheOwnedSourceRequiresARestrictedTokenAndThreeExactIds()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        Assert.ThrowsException<ArgumentException>(() => new DenoKvSandboxQuerySource(null!, ids));
        Assert.ThrowsException<ArgumentException>(() => new DenoKvSandboxQuerySource("short", ids));
        Assert.ThrowsException<ArgumentException>(() => new DenoKvSandboxQuerySource(new string('A', 64), ids));
        Assert.ThrowsException<ArgumentException>(() => new DenoKvSandboxQuerySource(Token, null!));
        Assert.ThrowsException<ArgumentException>(() => new DenoKvSandboxQuerySource(Token, ids.Take(2).ToArray()));
        Assert.ThrowsException<ArgumentException>(() => new DenoKvSandboxQuerySource(Token, new[] { ids[0], ids[1], Guid.Empty }));
        Assert.ThrowsException<ArgumentException>(() => new DenoKvSandboxQuerySource(Token, new[] { ids[0], ids[1], ids[1] }));
    }

    [TestMethod]
    public async Task TheOwnedSourceStaysInactiveWithoutItsHostAndRefusesQueries()
    {
        var ids = new[] { Row, Guid.NewGuid(), Guid.NewGuid() };
        using var source = new DenoKvSandboxQuerySource(Token, ids);
        Assert.AreEqual(Deno, source.QueryProviderType);
        Assert.IsNotNull(source.QueryCapabilities);
        Assert.IsFalse(source.IsQuerySourceActivated);
        Assert.AreEqual("DenoDeployOASIS", source.ProviderName);

        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(Deno).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Actor, Deno, new[] { Row }).Result).Result
            .Where(h => h.Id == Row);
        var plan = CosmicQueryPlanner.Plan(query.Result, Deno, new[] { new CosmicQueryTarget(Deno, source.QueryCapabilities) }).Result;
        Assert.IsTrue((await source.ExecuteCosmicQueryAsync(plan)).IsError);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var activation = await source.ActivateQuerySourceAsync(timeout.Token);
        Assert.IsTrue(activation.IsError || !activation.Result);
        Assert.IsFalse(source.IsQuerySourceActivated);
        var sync = source.ActivateProvider();
        Assert.IsTrue(sync.IsError || !sync.Result);
        Assert.IsTrue(source.DeActivateProvider().Result);
        Assert.IsTrue((await source.DeActivateProviderAsync()).Result);
    }
}
