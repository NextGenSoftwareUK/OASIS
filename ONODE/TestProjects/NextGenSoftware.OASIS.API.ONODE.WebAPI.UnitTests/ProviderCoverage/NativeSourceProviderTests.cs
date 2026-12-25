using System.Text.Json;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.RavenDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SupabaseOASIS;
using NextGenSoftware.OASIS.API.Providers.TursoOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.ProviderCoverage;

// The WebAPI namespace has its own Avatar entity, which would win over the using above.
using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// Turso's pipeline protocol and Supabase's PostgREST protocol on loopback (storage, native import and virtual queries), and
/// the refusals each native reader makes before contacting anything. Tests in this assembly run one at a time, so the
/// loopback allowance is set and restored around each use. Signed: Tess (Claude).
/// </summary>
public class NativeSourceProviderTests
{
    private static async Task AllowingLoopback(Func<Task> test)
    {
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try { await test(); }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }

    private static NativeConnection Connection(params (string Key, string Value)[] settings)
        => new(settings.ToDictionary(setting => setting.Key, setting => setting.Value));

    private static NativeRecordFilter Filter(string field, object value,
        CosmicQueryComparisonOperator operation = CosmicQueryComparisonOperator.Equal,
        NativeRecordFunction function = NativeRecordFunction.None) => new(field, operation, value, function);

    private static readonly NativeRecordFilter[][] Predicates =
    {
        new[] { Filter("name", "a"), Filter("name", "a", CosmicQueryComparisonOperator.NotEqual) },
        new[] { Filter("name", "a", function: NativeRecordFunction.Contains), Filter("name", "a", function: NativeRecordFunction.StartsWith),
            Filter("name", "a", CosmicQueryComparisonOperator.NotEqual, NativeRecordFunction.EndsWith) },
        new[] { Filter("id", 1, CosmicQueryComparisonOperator.GreaterThan), Filter("id", 2L, CosmicQueryComparisonOperator.LessThanOrEqual),
            Filter("id", 1.5, CosmicQueryComparisonOperator.GreaterThanOrEqual), Filter("id", 9, CosmicQueryComparisonOperator.LessThan) },
        new[] { Filter("name", true), Filter("name", Guid.Empty) }
    };

    // ─── Turso ────────────────────────────────────────────────────────────────

    private readonly List<string?[]> _tursoAvatars = new();

    private LoopbackServer.Reply Turso(System.Net.HttpListenerRequest request, string body)
    {
        using var document = JsonDocument.Parse(body);
        var first = document.RootElement.GetProperty("requests")[0];
        var type = first.GetProperty("type").GetString()!;
        var sql = first.TryGetProperty("stmt", out var statement) ? statement.GetProperty("sql").GetString()! : "";
        var args = first.TryGetProperty("stmt", out statement) && statement.TryGetProperty("args", out var list)
            ? list.EnumerateArray().Select(arg => arg.TryGetProperty("value", out var value) ? value.ToString() : null).ToArray()
            : Array.Empty<string?>();

        object Cell(string kind, object? value) => new { type = kind, value };
        var columns = new[] { "data_json" };
        var rows = new List<object[]>();
        if (sql.StartsWith("INSERT INTO oasis_avatars(")) _tursoAvatars.Add(args);
        else if (sql.StartsWith("SELECT data_json FROM oasis_avatars"))
            rows.AddRange(_tursoAvatars.Where(row => args.Length == 0 || row.Take(3).Contains(args[0]))
                .Select(row => new[] { Cell("text", row[4]) }));
        else if (sql.Contains("sqlite_master"))
        {
            columns = new[] { "name" };
            rows.Add(new[] { Cell("text", "people") });
            rows.Add(new[] { Cell("text", "oasis_avatars") });
        }
        else if (sql.StartsWith("SELECT name, pk"))
        {
            columns = new[] { "name", "pk" };
            rows.Add(new[] { Cell("text", "id"), Cell("integer", "1") });
            rows.Add(new[] { Cell("text", "name"), Cell("integer", "0") });
        }
        else if (sql.StartsWith("SELECT name FROM pragma_table_info"))
        {
            columns = new[] { "name" };
            rows.Add(new[] { Cell("text", "id") });
            rows.Add(new[] { Cell("text", "name") });
        }
        else if (sql.Contains("FROM \"people\""))
        {
            columns = new[] { "id", "name" };
            rows.Add(new[] { Cell("integer", "1"), Cell("text", "Ada") });
            rows.Add(new[] { Cell("integer", "2"), Cell("text", "Bo") });
        }

        return new(200, JsonSerializer.Serialize(new
        {
            results = new object[]
            {
                new { type = "ok", response = new { type, result = new { cols = columns.Select(name => new { name }), rows, affected_row_count = 1 } } },
                new { type = "ok", response = new { type = "close" } }
            }
        }));
    }

    [Fact]
    public async Task Turso_saves_and_loads_avatars_through_the_pipeline()
    {
        using var server = new LoopbackServer(Turso);
        var provider = new TursoOASIS(server.Url, "token");
        var activated = await provider.ActivateProviderAsync();
        activated.IsError.Should().BeFalse(activated.Message);

        (await provider.LoadAvatarAsync(Guid.NewGuid())).IsError.Should().BeTrue();
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "turso-user", Email = "turso@example.invalid" };
        var saved = await provider.SaveAvatarAsync(avatar);
        saved.IsError.Should().BeFalse(saved.Message);

        (await provider.LoadAvatarAsync(avatar.Id)).Result.Username.Should().Be("turso-user");
        (await provider.LoadAvatarByUsernameAsync("turso-user")).Result.Id.Should().Be(avatar.Id);
        (await provider.LoadAvatarByEmailAsync("turso@example.invalid")).Result.Id.Should().Be(avatar.Id);
        (await provider.LoadAllAvatarsAsync()).Result.Should().ContainSingle();
        (await provider.DeActivateProviderAsync()).Result.Should().BeTrue();
    }

    [Fact]
    public Task Turso_native_reader_and_virtual_queries_read_the_callers_table() => AllowingLoopback(async () =>
    {
        using var server = new LoopbackServer(Turso);
        var provider = new TursoOASIS(server.Url, "token");
        var connection = Connection(("url", server.Url), ("authToken", "secret-token"));

        var sources = await provider.ListNativeDataSourcesAsync(connection);
        sources.IsError.Should().BeFalse(sources.Message);
        sources.Result.Select(source => source.Name).Should().Equal("people");

        var page = await provider.ReadNativeRecordsAsync("people", null!, 1, connection);
        page.IsError.Should().BeFalse(page.Message);
        page.Result.Records.Should().ContainSingle();
        page.Result.ContinuationToken.Should().NotBeNull();
        (await provider.ReadNativeRecordsAsync("people", page.Result.ContinuationToken, 5, connection)).IsError.Should().BeFalse();
        (await provider.ReadNativeRecordsAsync("people", "[]", 5, connection)).IsError.Should().BeTrue();
        (await provider.ReadNativeRecordsAsync("other", null!, 5, connection)).IsError.Should().BeTrue();

        foreach (var filters in Predicates)
        {
            var queried = await provider.QueryNativePredicateRecordsAsync("people", filters, new[] { "name" }, 10, connection);
            queried.IsError.Should().BeFalse(queried.Message);
        }
        (await provider.QueryNativeRecordsAsync("people", "missing", "a", new[] { "name" }, 10, connection)).ErrorCode
            .Should().Be("NATIVE_QUERY_INVALID");
    });

    [Fact]
    public async Task Turso_refuses_bad_connections_and_queries_before_contacting_anything()
    {
        var provider = new TursoOASIS("http://127.0.0.1:1", "token");
        provider.DescribeNativeConnection(Connection(("url", "libsql://DB.example.invalid"))).Should().Be("turso://db.example.invalid");
        FluentActions.Invoking(() => provider.DescribeVirtualQueryConnection(null!)).Should().Throw<NativeConnectionRefusedException>();
        FluentActions.Invoking(() => provider.DescribeNativeConnection(Connection(("url", "https://user@db.example.invalid"))))
            .Should().Throw<NativeConnectionRefusedException>();
        (await provider.ListNativeDataSourcesAsync()).ErrorCode.Should().Be("NATIVE_IMPORT_CONNECTION_REFUSED");
        (await provider.ReadNativeRecordsAsync("people", null!, 0)).ErrorCode.Should().Be("NATIVE_IMPORT_READ_FAILED");
        (await provider.QueryNativeRecordsAsync("people", "name", "a", new[] { "name" }, 0)).ErrorCode.Should().Be("NATIVE_QUERY_INVALID");
    }

    // ─── Supabase ─────────────────────────────────────────────────────────────

    private string? _supabaseAvatar;

    private LoopbackServer.Reply Supabase(System.Net.HttpListenerRequest request, string body)
    {
        var path = request.Url!.AbsolutePath;
        if (path == "/rest/v1/")
            return new(200, "{\"definitions\":{\"people\":{\"properties\":{\"id\":{\"format\":\"bigint\",\"description\":\"<pk/>\"},"
                + "\"name\":{\"format\":\"text\"}}},\"oasis_avatars\":{\"properties\":{}}}}");
        if (path == "/rest/v1/people")
            return new(200, "[{\"id\":1,\"name\":\"Ada\"},{\"id\":2,\"name\":\"Bo\"}]");
        if (path == "/rest/v1/oasis_holons")
            // An unmigrated table answers 400 for the generated CQL columns.
            return request.Url.Query.Contains("cql_name") ? new(400, "{}") : new(200, "[]");
        if (path == "/rest/v1/oasis_avatars" && request.HttpMethod == "POST")
        {
            _supabaseAvatar = body;
            return new(201, "[" + body + "]");
        }
        if (path == "/rest/v1/oasis_avatars")
            return _supabaseAvatar == null ? new(200, "[]", "*/0") : new(200, "[" + _supabaseAvatar + "]", "0-0/1");
        return new(404, "{}");
    }

    [Fact]
    public async Task Supabase_saves_and_loads_avatars_through_postgrest()
    {
        using var server = new LoopbackServer(Supabase);
        var provider = new SupabaseOASIS(server.Url, "key");
        var activated = await provider.ActivateProviderAsync();
        activated.IsError.Should().BeFalse(activated.Message);

        (await provider.LoadAvatarAsync(Guid.NewGuid())).IsError.Should().BeTrue();
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "supa-user", Email = "supa@example.invalid" };
        var saved = await provider.SaveAvatarAsync(avatar);
        saved.IsError.Should().BeFalse(saved.Message);

        var loaded = await provider.LoadAvatarAsync(avatar.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Username.Should().Be("supa-user");
        (await provider.LoadAvatarByUsernameAsync("supa-user")).Result.Id.Should().Be(avatar.Id);
        (await provider.LoadAllAvatarsAsync()).Result.Should().ContainSingle();
        (await provider.DeActivateProviderAsync()).Result.Should().BeTrue();
    }

    [Fact]
    public Task Supabase_native_reader_and_virtual_queries_read_the_callers_table() => AllowingLoopback(async () =>
    {
        using var server = new LoopbackServer(Supabase);
        var provider = new SupabaseOASIS(server.Url, "key");
        var connection = Connection(("url", server.Url), ("apiKey", "secret-key"));

        var sources = await provider.ListNativeDataSourcesAsync(connection);
        sources.IsError.Should().BeFalse(sources.Message);
        sources.Result.Select(source => source.Name).Should().Equal("people");

        var page = await provider.ReadNativeRecordsAsync("people", null!, 1, connection);
        page.IsError.Should().BeFalse(page.Message);
        page.Result.ContinuationToken.Should().NotBeNull();
        (await provider.ReadNativeRecordsAsync("people", page.Result.ContinuationToken, 5, connection)).IsError.Should().BeFalse();
        (await provider.ReadNativeRecordsAsync("other", null!, 5, connection)).IsError.Should().BeTrue();

        foreach (var filters in Predicates)
        {
            var queried = await provider.QueryNativePredicateRecordsAsync("people", filters, new[] { "name" }, 10, connection);
            queried.IsError.Should().BeFalse(queried.Message);
        }
        (await provider.QueryNativeRecordsAsync("people", "missing", "a", new[] { "name" }, 10, connection)).ErrorCode
            .Should().Be("NATIVE_QUERY_INVALID");
    });

    [Fact]
    public async Task Supabase_refuses_bad_configuration_and_connections()
    {
        FluentActions.Invoking(() => new SupabaseOASIS("http://db.example.invalid", "key")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new SupabaseOASIS("https://db.example.invalid", " ")).Should().Throw<ArgumentException>();
        var provider = new SupabaseOASIS("https://db.example.invalid", "key");
        provider.DescribeNativeConnection(Connection(("url", "https://DB.example.invalid"), ("apiKey", "key")))
            .Should().Be("supabase://db.example.invalid/public");
        (await provider.ListNativeDataSourcesAsync()).ErrorCode.Should().Be("NATIVE_IMPORT_CONNECTION_REFUSED");
        (await provider.QueryNativeRecordsAsync("people", "name", "a", new[] { "name" }, 0)).ErrorCode.Should().Be("NATIVE_QUERY_INVALID");
    }

    // ─── RavenDB ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task RavenDB_native_reader_refuses_before_contacting_anything()
    {
        var provider = new RavenDBOASIS(new[] { "http://127.0.0.1:1" });
        provider.DescribeNativeConnection(Connection(("url", "https://Raven.example.invalid"), ("database", "shop")))
            .Should().Be("ravendb://raven.example.invalid/shop");
        FluentActions.Invoking(() => provider.DescribeVirtualQueryConnection(null!)).Should().Throw<NativeConnectionRefusedException>();
        FluentActions.Invoking(() => provider.DescribeNativeConnection(Connection(("url", "https://raven.example.invalid"), ("nope", "x"))))
            .Should().Throw<NativeConnectionRefusedException>();
        (await provider.ListNativeDataSourcesAsync()).ErrorCode.Should().Be("NATIVE_IMPORT_CONNECTION_REFUSED");
        (await provider.ReadNativeRecordsAsync("people", null!, 0)).IsError.Should().BeTrue();
        (await provider.ReadNativeRecordsAsync("people", null!, 5)).ErrorCode.Should().Be("NATIVE_IMPORT_CONNECTION_REFUSED");
        (await provider.QueryNativeRecordsAsync("people", "", "a", new[] { "name" }, 10)).ErrorCode.Should().Be("NATIVE_QUERY_INVALID");
    }
}
