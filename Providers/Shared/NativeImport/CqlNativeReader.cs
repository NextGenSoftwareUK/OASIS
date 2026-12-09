#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Security.Authentication;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Cassandra;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.Providers.Shared.NativeImport;

/// <summary>
/// Native data import shared by the Cassandra and ScyllaDB providers (compiled into each): the tables of one keyspace are
/// sources and rows are records keyed by their primary key. Only SELECT statements are sent.
/// </summary>
internal sealed class CqlNativeReader
{
    private const int MaximumPage = 500;
    private static readonly string[] Settings = { "host", "port", "keyspace", "datacenter", "username", "password", "tables", "tls" };
    private static readonly Regex Identifier = new("^[A-Za-z0-9_]{1,48}$", RegexOptions.CultureInvariant);

    private readonly string _product;

    public CqlNativeReader(string product) => _product = product;

    public string Describe(NativeConnection? connection)
    {
        if (connection == null) return null!;
        var target = Parse(connection);
        return $"{_product.ToLowerInvariant()}://{target.Host.ToLowerInvariant()}:{target.Port}/{target.Keyspace}";
    }

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListAsync(NativeConnection? connection, CancellationToken cancellationToken)
    {
        var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
        try
        {
            var target = Parse(connection);
            using var cluster = await ConnectAsync(target, connection!, cancellationToken).ConfigureAwait(false);
            using var session = await cluster.ConnectAsync().ConfigureAwait(false);
            var rows = await session.ExecuteAsync(new SimpleStatement(
                "SELECT table_name FROM system_schema.tables WHERE keyspace_name = ?", target.Keyspace)).ConfigureAwait(false);
            result.Result = rows.Select(row => row.GetValue<string>("table_name")).Where(target.Allows)
                .OrderBy(name => name, StringComparer.Ordinal).Select(name => new NativeDataSource(name, "table", null)).ToList();
            result.Message = $"{result.Result.Count} tables in {_product} keyspace '{target.Keyspace}'.";
        }
        catch (Exception cause) when (IsFailure(cause))
        {
            Fail(result, connection, cause, $"Listing {_product} tables failed", "NATIVE_IMPORT_LIST_FAILED");
        }
        return result;
    }

    public async Task<OASISResult<NativeRecordPage>> ReadAsync(string sourceName, string? continuationToken, int pageSize,
        NativeConnection? connection, CancellationToken cancellationToken)
    {
        var result = new OASISResult<NativeRecordPage>();
        try
        {
            if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
            var target = Parse(connection);
            if (sourceName == null || !target.Allows(sourceName))
                throw new ArgumentException($"'{sourceName}' is not an importable table of this connection.");
            using var cluster = await ConnectAsync(target, connection!, cancellationToken).ConfigureAwait(false);
            using var session = await cluster.ConnectAsync().ConfigureAwait(false);

            var columns = (await session.ExecuteAsync(new SimpleStatement(
                    "SELECT column_name, kind, position FROM system_schema.columns WHERE keyspace_name = ? AND table_name = ?",
                    target.Keyspace, sourceName)).ConfigureAwait(false))
                .Select(row => (Name: row.GetValue<string>("column_name"), Kind: row.GetValue<string>("kind"),
                    Position: row.GetValue<int>("position"))).ToList();
            var keys = columns.Where(column => column.Kind is "partition_key" or "clustering")
                .OrderBy(column => column.Kind == "partition_key" ? 0 : 1).ThenBy(column => column.Position)
                .Select(column => column.Name).ToList();
            if (keys.Count == 0) throw new ArgumentException($"'{sourceName}' is not a table of keyspace '{target.Keyspace}'.");

            var statement = new SimpleStatement($"SELECT * FROM {Quote(target.Keyspace)}.{Quote(sourceName)}");
            statement.SetPageSize(Math.Min(pageSize, MaximumPage)).SetAutoPage(false);
            var state = continuationToken == null ? null : Convert.FromBase64String(continuationToken);
            var records = new List<NativeRecord>();
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                statement.SetPagingState(state);
                var page = await session.ExecuteAsync(statement).ConfigureAwait(false);
                var names = page.Columns.Select(column => column.Name).ToArray();
                // Only the rows of this page: enumerating beyond them would fetch the next one.
                foreach (var row in page.Take(page.GetAvailableWithoutFetching()))
                {
                    var fields = names.ToDictionary(name => name, name => Value(row.GetValue<object>(name)), StringComparer.Ordinal);
                    var key = JsonSerializer.Serialize(keys.Select(name => Convert.ToString(fields[name], CultureInfo.InvariantCulture)));
                    records.Add(new NativeRecord(sourceName, key, fields));
                }
                state = page.PagingState;
                // The server may answer a page with no rows and more to come; never hand back an empty page with a token.
            } while (records.Count == 0 && state != null);
            result.Result = new NativeRecordPage(records, state == null ? null! : Convert.ToBase64String(state));
        }
        catch (Exception cause) when (IsFailure(cause))
        {
            Fail(result, connection, cause, $"Reading {_product} table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
        }
        return result;
    }

    /// <summary>
    /// Virtual mapping query: the declared column types decide what can be compared, CQL filters in the cluster before the
    /// limit, and rows come back in the same token order import pages them. CQL has no not-equal, so it is refused.
    /// </summary>
    public async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryAsync(string sourceName, IReadOnlyList<NativeRecordFilter> filters,
        IReadOnlyList<string> fields, int limit, NativeConnection? connection, CancellationToken cancellationToken)
    {
        string[] requested;
        try
        {
            filters = NativeRecordFilter.Capture(filters);
            if (limit < 1 || limit > 100 || fields == null || fields.Count < 1 || fields.Count > 32) throw new ArgumentException();
            requested = fields.ToArray();
            if (requested.Any(string.IsNullOrWhiteSpace) || requested.Distinct(StringComparer.Ordinal).Count() != requested.Length)
                throw new ArgumentException();
        }
        catch (ArgumentException)
        {
            return QueryError("NATIVE_QUERY_INVALID", "Use one to eight typed predicates, one to 32 columns and a limit up to 100.");
        }

        try
        {
            var target = Parse(connection);
            if (sourceName == null || !target.Allows(sourceName))
                return QueryError("NATIVE_QUERY_INVALID", "The connection does not admit a table with that name.");
            using var cluster = await ConnectAsync(target, connection!, cancellationToken).ConfigureAwait(false);
            using var session = await cluster.ConnectAsync().ConfigureAwait(false);
            var columns = (await session.ExecuteAsync(new SimpleStatement(
                    "SELECT column_name, kind, position, type FROM system_schema.columns WHERE keyspace_name = ? AND table_name = ?",
                    target.Keyspace, sourceName)).ConfigureAwait(false))
                .Select(row => (Name: row.GetValue<string>("column_name"), Kind: row.GetValue<string>("kind"),
                    Position: row.GetValue<int>("position"), Type: row.GetValue<string>("type"))).ToList();
            var keys = columns.Where(column => column.Kind is "partition_key" or "clustering")
                .OrderBy(column => column.Kind == "partition_key" ? 0 : 1).ThenBy(column => column.Position)
                .Select(column => column.Name).ToList();
            if (keys.Count == 0 || requested.Any(field => columns.All(column => column.Name != field)))
                return QueryError("NATIVE_QUERY_INVALID", "The table and the selected columns must exist in the keyspace.");

            var predicates = new List<string>(filters.Count);
            var values = new List<object>(filters.Count);
            foreach (var filter in filters)
            {
                var column = columns.FirstOrDefault(candidate => candidate.Name == filter.Field);
                var symbol = filter.Operator switch
                {
                    CosmicQueryComparisonOperator.Equal => "=",
                    CosmicQueryComparisonOperator.GreaterThan => ">",
                    CosmicQueryComparisonOperator.GreaterThanOrEqual => ">=",
                    CosmicQueryComparisonOperator.LessThan => "<",
                    CosmicQueryComparisonOperator.LessThanOrEqual => "<=",
                    _ => null
                };
                var operand = column.Name == null || filter.Function != NativeRecordFunction.None ? null : Operand(column.Type, filter.Value, symbol);
                if (symbol == null || operand == null || symbol != "=" && column.Kind == "partition_key")
                    return QueryError("NATIVE_QUERY_INVALID", "CQL compares text, booleans and UUIDs by equality and numbers by " +
                        "equality or order (not partition keys); not-equal and string functions are refused.");
                predicates.Add(Quote(column.Name!) + " " + symbol + " ?");
                values.Add(operand);
            }

            var cql = $"SELECT * FROM {Quote(target.Keyspace)}.{Quote(sourceName)} WHERE {string.Join(" AND ", predicates)} " +
                $"LIMIT {limit} ALLOW FILTERING";
            var prepared = await session.PrepareAsync(cql).ConfigureAwait(false);
            var rows = await session.ExecuteAsync(prepared.Bind(values.ToArray())).ConfigureAwait(false);
            var names = rows.Columns.Select(column => column.Name).ToArray();
            var records = new List<NativeRecord>(limit);
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var all = names.ToDictionary(name => name, name => Value(row.GetValue<object>(name)), StringComparer.Ordinal);
                var key = JsonSerializer.Serialize(keys.Select(name => Convert.ToString(all[name], CultureInfo.InvariantCulture)));
                records.Add(new NativeRecord(sourceName, key, requested.ToDictionary(name => name, name => all[name], StringComparer.Ordinal)));
            }
            return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException)
        {
            return QueryError("NATIVE_IMPORT_CONNECTION_REFUSED", $"The named {_product} connection cannot be used.");
        }
        catch (Exception cause) when (IsFailure(cause))
        {
            return QueryError("NATIVE_QUERY_FAILED", $"The native {_product} query failed.");
        }
    }

    /// <summary>The value as the driver binds it to a column of this type, or null when the two cannot be compared exactly.</summary>
    private static object? Operand(string type, object value, string? symbol) => (type, value) switch
    {
        ("text" or "varchar" or "ascii", string { Length: <= 4096 } text) when symbol == "=" => text,
        ("boolean", bool flag) when symbol == "=" => flag,
        ("uuid", Guid id) when symbol == "=" => id,
        ("int", int number) => number,
        ("int", long number) when number is >= int.MinValue and <= int.MaxValue => (int)number,
        ("bigint", int number) => (long)number,
        ("bigint", long number) => number,
        ("smallint", int number) when number is >= short.MinValue and <= short.MaxValue => (short)number,
        ("tinyint", int number) when number is >= sbyte.MinValue and <= sbyte.MaxValue => (sbyte)number,
        ("double", double number) when double.IsFinite(number) => number,
        _ => null
    };

    private static OASISResult<IReadOnlyList<NativeRecord>> QueryError(string code, string message) =>
        new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private static async Task<ICluster> ConnectAsync(Target target, NativeConnection connection, CancellationToken cancellationToken)
    {
        // One checked address for every connection: the name is resolved here once, and whatever other node addresses the
        // cluster reports are translated back to it, so the server is never led to a host that was not checked.
        IPAddress address;
        if (NativeConnectionGuard.AllowPrivate && IPAddress.TryParse(target.Host, out var literal)) address = literal;
        else if (NativeConnectionGuard.AllowPrivate)
            address = (await Dns.GetHostAddressesAsync(target.Host, cancellationToken).ConfigureAwait(false)).First();
        else address = (await NativeConnectionGuard.ResolvePublicAsync(target.Host, cancellationToken).ConfigureAwait(false)).First();

        var builder = Cluster.Builder()
            .AddContactPoint(new IPEndPoint(address, target.Port))
            .WithAddressTranslator(new SingleEndpoint(new IPEndPoint(address, target.Port)))
            .WithQueryTimeout((int)NativeImportOptions.ReadTimeout.TotalMilliseconds)
            .WithSocketOptions(new SocketOptions()
                .SetConnectTimeoutMillis((int)NativeImportOptions.ConnectTimeout.TotalMilliseconds)
                .SetReadTimeoutMillis((int)NativeImportOptions.ReadTimeout.TotalMilliseconds))
            .WithReconnectionPolicy(new ConstantReconnectionPolicy(60000));
        if (target.Datacenter != null)
            builder = builder.WithLoadBalancingPolicy(new DCAwareRoundRobinPolicy(target.Datacenter));
        var username = connection.Optional("username");
        if (username != null) builder = builder.WithCredentials(username, connection.Require("password"));
        if (target.Tls)
            builder = builder.WithSSL(new SSLOptions(SslProtocols.None, true,
                    (_, _, _, errors) => errors == System.Net.Security.SslPolicyErrors.None)
                .SetHostNameResolver(_ => target.Host));
        return builder.Build();
    }

    private sealed class SingleEndpoint : IAddressTranslator
    {
        private readonly IPEndPoint _endpoint;
        public SingleEndpoint(IPEndPoint endpoint) => _endpoint = endpoint;
        public IPEndPoint Translate(IPEndPoint address) => _endpoint;
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static object Value(object? value) => value switch
    {
        null => null!,
        string or bool or int or long or double or decimal or Guid => value,
        sbyte number => (int)number,
        short number => (int)number,
        float number => float.IsFinite(number) ? (double)number : number.ToString(CultureInfo.InvariantCulture),
        byte[] bytes => Convert.ToBase64String(bytes),
        DateTimeOffset moment => moment.UtcDateTime,
        TimeUuid id => id.ToGuid(),
        IDictionary map => JsonSerializer.Serialize(map.Keys.Cast<object>()
            .ToDictionary(key => Convert.ToString(key, CultureInfo.InvariantCulture)!, key => Value(map[key]), StringComparer.Ordinal)),
        IEnumerable items => JsonSerializer.Serialize(items.Cast<object>().Select(Value)),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!
    };

    private static bool IsFailure(Exception cause) =>
        cause is DriverException or InvalidOperationException or ArgumentException or FormatException or TimeoutException
            or System.Security.Authentication.AuthenticationException or System.Net.Sockets.SocketException or JsonException;

    private static void Fail<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
    {
        var message = connection?.Redact(cause.Message, "password") ?? cause.Message;
        var refused = cause is NativeConnectionRefusedException;
        OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
        result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
    }

    private Target Parse(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException($"{_product} native import has no configured store: send a connection.");
        connection.RequireOnly(Settings);
        var host = connection.Require("host").Trim();
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
            throw new NativeConnectionRefusedException("'host' must be one host name or IP address.");
        var port = 9042;
        var text = connection.Optional("port");
        if (text != null && (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
            throw new NativeConnectionRefusedException("'port' must be a number from 1 to 65535.");
        var keyspace = connection.Require("keyspace");
        if (!Identifier.IsMatch(keyspace) || keyspace.StartsWith("system", StringComparison.OrdinalIgnoreCase))
            throw new NativeConnectionRefusedException("'keyspace' must name an application keyspace.");
        var tls = (connection.Optional("tls") ?? "true").ToLowerInvariant() switch
        {
            "true" => true,
            "false" when NativeConnectionGuard.AllowPrivate => false,
            _ => throw new NativeConnectionRefusedException("'tls' must be 'true': native import does not send credentials unencrypted.")
        };
        return new Target(host, port, keyspace, connection.Optional("datacenter"), tls,
            (connection.Optional("tables") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private sealed record Target(string Host, int Port, string Keyspace, string? Datacenter, bool Tls, string[] Tables)
    {
        /// <summary>OASIS's own tables are never read.</summary>
        public bool Allows(string name) => Identifier.IsMatch(name) && !name.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase)
            && (Tables.Length == 0 || Tables.Contains(name, StringComparer.Ordinal));
    }
}
