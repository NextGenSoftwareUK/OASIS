#nullable enable

using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;
using DuckDB.NET.Data;

namespace NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS;

public sealed class MotherDuckNativeTableReader : INativeDataQueryProvider
{
    private static readonly Regex NativeIdentifier = new(@"^[A-Za-z][A-Za-z0-9_]{0,62}$", RegexOptions.CultureInvariant);
    private const int NativeRowLimit = 500;
    private const int NativePageByteLimit = 4 * 1024 * 1024;

    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.MotherDuckOASIS;

    public string DescribeNativeConnection(NativeConnection connection) => NativeTable.Parse(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection connection) => DescribeNativeConnection(connection);

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var target = NativeTable.Parse(connection);
            using var timeout = CreateNativeTimeout(cancellationToken);
            await using var session = new DuckDBConnection(target.ConnectionString);
            await session.OpenAsync(timeout.Token).ConfigureAwait(false);
            await VerifyNativeTableAsync(session, target, timeout.Token).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<NativeDataSource>>(
                [new NativeDataSource(target.Table, "MotherDuck base table", null)]) { IsLoaded = true };
        }
        catch (Exception cause) when (IsNativeReadFailure(cause, cancellationToken))
        {
            return NativeReadFailure<IReadOnlyList<NativeDataSource>>(cause, "NATIVE_IMPORT_LIST_FAILED");
        }
    }

    public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var target = NativeTable.Parse(connection);
            if (sourceName != target.Table || pageSize is < 1 or > 1000)
                throw new NativeConnectionRefusedException("Select the configured MotherDuck table and a page size from one to 1000.");
            var scope = NativeJsonFile.Scope(target.Identity, []);
            var previous = ParseNativeCursor(continuationToken, scope);
            var limit = Math.Min(pageSize, NativeRowLimit);
            using var timeout = CreateNativeTimeout(cancellationToken);
            await using var session = new DuckDBConnection(target.ConnectionString);
            await session.OpenAsync(timeout.Token).ConfigureAwait(false);
            await VerifyNativeTableAsync(session, target, timeout.Token).ConfigureAwait(false);
            await using var command = session.CreateCommand();
            var key = QuoteNative(target.Key);
            command.CommandText = $"SELECT * FROM {target.QualifiedTable}"
                + (previous.HasValue ? $" WHERE {key} > $after" : string.Empty)
                + $" ORDER BY {key} ASC NULLS FIRST LIMIT {limit + 1}";
            if (previous.HasValue)
                command.Parameters.Add(new DuckDBParameter("after", previous.Value));

            await using var rows = await command.ExecuteReaderAsync(timeout.Token).ConfigureAwait(false);
            var keyOrdinal = rows.GetOrdinal(target.Key);
            if (rows.FieldCount > 128 || rows.GetName(keyOrdinal) != target.Key)
                throw new InvalidDataException("The MotherDuck table has an unsupported field count or key.");
            var records = new List<NativeRecord>(limit);
            var fieldNames = Enumerable.Range(0, rows.FieldCount).Select(rows.GetName).ToArray();
            var remainingBytes = NativePageByteLimit;
            while (await rows.ReadAsync(timeout.Token).ConfigureAwait(false))
            {
                var actual = ReadNativeKey(rows.GetValue(keyOrdinal));
                if (previous.HasValue && actual <= previous.Value)
                    throw new InvalidDataException("The MotherDuck key must be unique across the entire selection.");
                if (records.Count == limit)
                    return NativePage(records, FormattableString.Invariant($"{scope}:{previous}"));

                var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                for (var i = 0; i < fieldNames.Length; i++)
                {
                    var value = rows.GetValue(i);
                    remainingBytes -= Encoding.UTF8.GetByteCount(fieldNames[i]) + (value switch
                    {
                        string text => Encoding.UTF8.GetByteCount(text),
                        byte[] bytes => bytes.Length,
                        _ => 64
                    });
                    if (remainingBytes < 0)
                        throw new InvalidDataException("The MotherDuck page exceeded its byte limit.");
                    fields.Add(fieldNames[i], value is DBNull ? null! : value);
                }
                records.Add(new NativeRecord(sourceName, FormattableString.Invariant($"[{actual}]"), fields));
                previous = actual;
            }
            return NativePage(records, null);
        }
        catch (Exception cause) when (IsNativeReadFailure(cause, cancellationToken))
        {
            return NativeReadFailure<NativeRecordPage>(cause, "NATIVE_IMPORT_READ_FAILED");
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => QueryNativeRecordsAsync(
            sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches), fields,
                limit, connection, cancellationToken);
        }
        catch (ArgumentException cause)
        {
            return Task.FromResult(NativeReadFailure<IReadOnlyList<NativeRecord>>(cause, "NATIVE_QUERY_INVALID"));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => NativeScanQuery.RunAsync(
            this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task VerifyNativeTableAsync(DbConnection session, NativeTable target, CancellationToken token)
    {
        await using var command = session.CreateCommand();
        command.CommandText = """
            SELECT table_name FROM information_schema.tables
            WHERE table_catalog = $catalog AND table_schema = $schema AND table_name = $table
              AND table_type = 'BASE TABLE'
            LIMIT 2
            """;
        command.Parameters.Add(new DuckDBParameter("catalog", target.Database));
        command.Parameters.Add(new DuckDBParameter("schema", target.Schema));
        command.Parameters.Add(new DuckDBParameter("table", target.Table));
        await using var rows = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await rows.ReadAsync(token).ConfigureAwait(false) || rows.GetString(0) != target.Table ||
            await rows.ReadAsync(token).ConfigureAwait(false))
            throw new NativeConnectionRefusedException("The selected MotherDuck base table is unavailable.");
    }

    private static CancellationTokenSource CreateNativeTimeout(CancellationToken token)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(NativeImportOptions.ReadTimeout);
        return timeout;
    }

    private static string QuoteNative(string identifier) => $"\"{identifier}\"";

    private static long? ParseNativeCursor(string? cursor, string scope)
    {
        if (cursor == null)
            return null;
        var prefix = scope + ":";
        if (!cursor.StartsWith(prefix, StringComparison.Ordinal)
            || !long.TryParse(cursor.AsSpan(prefix.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            throw new NativeConnectionRefusedException("The MotherDuck cursor does not belong to this selection.");
        return value;
    }

    private static long ReadNativeKey(object value) => value switch
    {
        long number => number,
        int number => number,
        short number => number,
        sbyte number => number,
        decimal number when decimal.Truncate(number) == number && number is >= long.MinValue and <= long.MaxValue => (long)number,
        _ => throw new InvalidDataException("The MotherDuck key must be a non-null signed 64-bit integer.")
    };

    private static OASISResult<NativeRecordPage> NativePage(List<NativeRecord> records, string? next) =>
        new(new NativeRecordPage(records.AsReadOnly(), next!)) { IsLoaded = true };

    private static bool IsNativeReadFailure(Exception cause, CancellationToken token) =>
        cause is DbException or ArgumentException or InvalidDataException or InvalidOperationException or OverflowException
        || cause is OperationCanceledException && !token.IsCancellationRequested;

    private static OASISResult<T> NativeReadFailure<T>(Exception cause, string code) => new()
    {
        IsError = true,
        ErrorCount = 1,
        ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code,
        Message = cause is NativeConnectionRefusedException ? cause.Message : "The selected MotherDuck application data could not be read."
    };

    private sealed record NativeTable(string Identity, string Database, string Schema, string Table, string Key, string ConnectionString)
    {
        internal string QualifiedTable => $"{QuoteNative(Database)}.{QuoteNative(Schema)}.{QuoteNative(Table)}";

        internal static NativeTable Parse(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("An explicit MotherDuck read-only connection is required.");
            connection.RequireOnly("database", "schema", "table", "keyColumn", "readerToken");
            var database = Identifier(connection.Require("database"));
            var schema = Identifier(connection.Optional("schema") ?? "main");
            var table = Identifier(connection.Require("table"));
            var key = Identifier(connection.Require("keyColumn"));
            if (table.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase) ||
                schema.Equals("information_schema", StringComparison.OrdinalIgnoreCase) ||
                schema.Equals("pg_catalog", StringComparison.OrdinalIgnoreCase))
                throw new NativeConnectionRefusedException("Select a MotherDuck application base table.");

            var token = connection.Require("readerToken");
            if (token.Length > 4096 || token.Any(ch => ch is < '!' or > '~'))
                throw new NativeConnectionRefusedException("Provide a valid MotherDuck Read Scaling token.");

            var identity = $"motherduck://{database}/{schema}/{table}?key={key}";
            var connectionString = MotherDuckOASIS.CreateConnectionString($"md:{database}?saas_mode=true&attach_mode=single", token);
            return new NativeTable(identity, database, schema, table, key, connectionString);
        }

        private static string Identifier(string value)
        {
            if (!NativeIdentifier.IsMatch(value))
                throw new NativeConnectionRefusedException("MotherDuck database, schema, table and key must be named identifiers.");
            return value;
        }
    }
}
