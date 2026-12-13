#nullable enable

using System;
using System.Collections.Generic;
using System.Data;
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
using Snowflake.Data.Client;

namespace NextGenSoftware.OASIS.API.Providers.SnowflakeOASIS;

public partial class SnowflakeOASIS : INativeDataQueryProvider
{
    private static readonly Regex NativeAccount = new(@"^[A-Za-z0-9_]+-[A-Za-z0-9_]+$", RegexOptions.CultureInvariant);
    private static readonly Regex NativeIdentifier = new(@"^[A-Z_][A-Z0-9_]{0,126}$", RegexOptions.CultureInvariant);
    private const int NativeRowLimit = 500;
    private const int NativePageByteLimit = 4 * 1024 * 1024;

    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.SnowflakeOASIS;

    public string DescribeNativeConnection(NativeConnection connection) => NativeTable.Parse(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection connection) => DescribeNativeConnection(connection);

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var target = NativeTable.Parse(connection);
            using var timeout = CreateNativeTimeout(cancellationToken);
            await using var session = target.CreateConnection();
            await session.OpenAsync(timeout.Token).ConfigureAwait(false);
            await VerifyNativeTableAsync(session, target, timeout.Token).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<NativeDataSource>>(
                [new NativeDataSource(target.Table, "Snowflake base table", null)]) { IsLoaded = true };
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
                throw new NativeConnectionRefusedException("Select the configured Snowflake table and a page size from one to 1000.");
            var scope = NativeJsonFile.Scope(target.Identity, []);
            var previous = ParseNativeCursor(continuationToken, scope);
            var limit = Math.Min(pageSize, NativeRowLimit);
            using var timeout = CreateNativeTimeout(cancellationToken);
            await using var session = target.CreateConnection();
            await session.OpenAsync(timeout.Token).ConfigureAwait(false);
            await VerifyNativeTableAsync(session, target, timeout.Token).ConfigureAwait(false);
            await using var command = session.CreateCommand();
            var key = QuoteNative(target.Key);
            command.CommandText = $"SELECT * FROM {target.QualifiedTable}"
                + (previous.HasValue ? $" WHERE {key} > ?" : string.Empty)
                + $" ORDER BY {key} ASC NULLS FIRST LIMIT {limit + 1}";
            if (previous.HasValue)
                BindNative(command, DbType.Int64, previous.Value);

            await using var rows = await command.ExecuteReaderAsync(timeout.Token).ConfigureAwait(false);
            var keyOrdinal = rows.GetOrdinal(target.Key);
            if (rows.FieldCount > 128 || rows.GetName(keyOrdinal) != target.Key)
                throw new InvalidDataException("The Snowflake table has an unsupported field count or key.");
            var records = new List<NativeRecord>(limit);
            var fieldNames = Enumerable.Range(0, rows.FieldCount).Select(rows.GetName).ToArray();
            var remainingBytes = NativePageByteLimit;
            while (await rows.ReadAsync(timeout.Token).ConfigureAwait(false))
            {
                var actual = ReadNativeKey(rows.GetValue(keyOrdinal));
                if (previous.HasValue && actual <= previous.Value)
                    throw new InvalidDataException("The Snowflake key must be unique across the entire selection.");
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
                        throw new InvalidDataException("The Snowflake page exceeded its byte limit.");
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
        command.CommandText = $"SELECT TABLE_NAME FROM {QuoteNative(target.Database)}.INFORMATION_SCHEMA.TABLES"
            + " WHERE TABLE_SCHEMA = ? AND TABLE_NAME = ? AND TABLE_TYPE = 'BASE TABLE' LIMIT 2";
        BindNative(command, DbType.String, target.Schema);
        BindNative(command, DbType.String, target.Table);
        await using var rows = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        if (!await rows.ReadAsync(token).ConfigureAwait(false) || rows.GetString(0) != target.Table)
            throw new NativeConnectionRefusedException("The selected Snowflake base table is unavailable.");
    }

    private static CancellationTokenSource CreateNativeTimeout(CancellationToken token)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(NativeImportOptions.ReadTimeout);
        return timeout;
    }

    private static string QuoteNative(string identifier) => $"\"{identifier}\"";

    private static void BindNative(DbCommand command, DbType type, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = (command.Parameters.Count + 1).ToString(CultureInfo.InvariantCulture);
        parameter.DbType = type;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static long? ParseNativeCursor(string? cursor, string scope)
    {
        if (cursor == null)
            return null;
        var prefix = scope + ":";
        if (!cursor.StartsWith(prefix, StringComparison.Ordinal)
            || !long.TryParse(cursor.AsSpan(prefix.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            throw new NativeConnectionRefusedException("The Snowflake cursor does not belong to this selection.");
        return value;
    }

    private static long ReadNativeKey(object value) => value switch
    {
        long number => number,
        int number => number,
        decimal number when decimal.Truncate(number) == number && number is >= long.MinValue and <= long.MaxValue => (long)number,
        _ => throw new InvalidDataException("The Snowflake key must be a non-null signed 64-bit integer.")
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
        Message = cause is NativeConnectionRefusedException ? cause.Message : "The selected Snowflake application data could not be read."
    };

    private sealed record NativeTable(string Identity, string Database, string Schema, string Table, string Key, string ConnectionString)
    {
        internal SnowflakeDbConnection CreateConnection() => new() { ConnectionString = ConnectionString };

        internal string QualifiedTable => $"{QuoteNative(Database)}.{QuoteNative(Schema)}.{QuoteNative(Table)}";

        internal static NativeTable Parse(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("An explicit Snowflake read-only connection is required.");
            connection.RequireOnly("account", "user", "warehouse", "role", "database", "schema", "table", "key", "password", "token", "programmaticAccessToken");
            var account = connection.Require("account");
            if (account.Length > 128 || !NativeAccount.IsMatch(account))
                throw new NativeConnectionRefusedException("Use the Snowflake organization-account identifier.");

            var database = Identifier(connection.Require("database"));
            var schema = Identifier(connection.Require("schema"));
            var table = Identifier(connection.Require("table"));
            var key = Identifier(connection.Require("key"));
            if (table.StartsWith("OASIS_", StringComparison.Ordinal) || schema == "INFORMATION_SCHEMA")
                throw new NativeConnectionRefusedException("Select a Snowflake application base table.");

            var password = connection.Optional("password");
            var token = connection.Optional("token");
            var programmatic = connection.Optional("programmaticAccessToken");
            if (new[] { password, token, programmatic }.Count(secret => secret != null) != 1)
                throw new NativeConnectionRefusedException("Provide exactly one Snowflake password, OAuth token or programmatic access token.");

            var settings = new DbConnectionStringBuilder
            {
                ["account"] = account,
                ["user"] = connection.Require("user"),
                ["warehouse"] = Identifier(connection.Require("warehouse")),
                ["role"] = Identifier(connection.Require("role")),
                ["db"] = database,
                ["schema"] = schema,
                ["PoolingEnabled"] = false
            };
            if (programmatic != null)
                settings["authenticator"] = "programmatic_access_token";
            else if (token != null)
                settings["authenticator"] = "oauth";
            else
                settings["password"] = password;

            if ((programmatic ?? token) is { } accessToken)
                settings["token"] = accessToken;

            var identity = $"snowflake://{account.ToLowerInvariant()}/{database}/{schema}/{table}?key={key}";
            return new NativeTable(identity, database, schema, table, key, settings.ConnectionString);
        }

        private static string Identifier(string value)
        {
            if (!NativeIdentifier.IsMatch(value))
                throw new NativeConnectionRefusedException("Snowflake database, schema, table, key, warehouse and role must be uppercase identifiers.");
            return value;
        }
    }
}
