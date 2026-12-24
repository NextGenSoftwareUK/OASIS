#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS;

/// <summary>
/// Native data import: reads another application's keys from a caller-supplied Redis connection with read commands only.
/// Each key pattern is a source and each matching key a record. There is no configured demo store.
/// </summary>
public partial class RedisOASIS : INativeDataImportProvider
{
    private static readonly string[] NativeConnectionSettings = { "host", "port", "username", "password", "database", "patterns", "tls" };
    private const string OasisKeyPrefix = "oasis/";

    public Core.Enums.ProviderType NativeDataProviderType => ProviderType.Value;

    public string DescribeNativeConnection(NativeConnection connection)
    {
        if (connection == null) return null!;
        var target = NativeTarget.Parse(connection);
        return $"redis://{target.Host.ToLowerInvariant()}:{target.Port}/{target.Database}";
    }

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
        CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
        try
        {
            var target = NativeTarget.Require(connection);
            await using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
            // A sign-in or network failure surfaces here. Counting would scan the whole keyspace per pattern, so counts are unknown.
            await client.GetDatabase(target.Database).PingAsync().ConfigureAwait(false);
            result.Result = target.Patterns.Select(pattern => new NativeDataSource(pattern, "key pattern", null)).ToList();
            result.Message = $"{target.Patterns.Length} key patterns in Redis database {target.Database}.";
        }
        catch (Exception cause) when (IsNativeFailure(cause))
        {
            NativeFailure(result, connection, cause, "Listing native Redis patterns failed", "NATIVE_IMPORT_LIST_FAILED");
        }
        return result;
    }

    public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
        NativeConnection connection = null!, CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<NativeRecordPage>();
        try
        {
            if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
            var target = NativeTarget.Require(connection);
            if (!target.Patterns.Contains(sourceName, StringComparer.Ordinal))
                throw new ArgumentException($"'{sourceName}' is not one of the connection's key patterns.");
            await using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
            var database = client.GetDatabase(target.Database);
            var server = client.GetServer(client.GetEndPoints().Single());

            // Pages follow ordinal key order. SCAN is unordered and may repeat keys, so each page scans the matching keys
            // and keeps only the next pageSize + 1 after the last one returned; memory stays bounded by the page.
            var next = new SortedSet<string>(StringComparer.Ordinal);
            await foreach (var found in server.KeysAsync(target.Database, sourceName, pageSize: 500).WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                var key = DecodeKey(found);
                if (key.StartsWith(OasisKeyPrefix, StringComparison.Ordinal)) continue;
                if (continuationToken != null && string.CompareOrdinal(key, continuationToken) <= 0) continue;
                next.Add(key);
                if (next.Count > pageSize + 1) next.Remove(next.Max!);
            }

            var records = new List<NativeRecord>();
            var page = next.Take(pageSize).ToList();
            foreach (var key in page)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fields = await ReadFieldsAsync(database, key).ConfigureAwait(false);
                if (fields != null) records.Add(new NativeRecord(sourceName, key, fields));
            }
            var more = next.Count > pageSize;
            if (records.Count == 0 && more)
                throw new InvalidOperationException("The keys on this page were removed while being read; run the import again.");
            result.Result = new NativeRecordPage(records, more ? page[^1] : null!);
        }
        catch (Exception cause) when (IsNativeFailure(cause))
        {
            NativeFailure(result, connection, cause, $"Reading native Redis keys '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
        }
        return result;
    }

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static string DecodeKey(RedisKey key)
    {
        try { return StrictUtf8.GetString((byte[])key!); }
        catch (DecoderFallbackException) { throw new FormatException("A matching key is not UTF-8 text, so it has no stable identity."); }
    }

    private static string Text(RedisValue value)
    {
        var bytes = (byte[])value!;
        try { return StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException) { return Convert.ToBase64String(bytes); }
    }

    /// <summary>Null when the key expired or was deleted after the scan.</summary>
    private static async Task<Dictionary<string, object>?> ReadFieldsAsync(IDatabase database, string key)
    {
        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
        switch (await database.KeyTypeAsync(key).ConfigureAwait(false))
        {
            case RedisType.None:
                return null;
            case RedisType.String:
                var value = await database.StringGetAsync(key).ConfigureAwait(false);
                if (value.IsNull) return null;
                AddStringValue(fields, Text(value));
                break;
            case RedisType.Hash:
                foreach (var entry in await database.HashGetAllAsync(key).ConfigureAwait(false))
                    fields[Text(entry.Name)] = Text(entry.Value);
                break;
            case RedisType.List:
                fields["value"] = JsonSerializer.Serialize((await database.ListRangeAsync(key).ConfigureAwait(false)).Select(Text));
                break;
            case RedisType.Set:
                fields["value"] = JsonSerializer.Serialize((await database.SetMembersAsync(key).ConfigureAwait(false))
                    .Select(Text).OrderBy(member => member, StringComparer.Ordinal));
                break;
            case RedisType.SortedSet:
                fields["value"] = JsonSerializer.Serialize((await database.SortedSetRangeByRankWithScoresAsync(key).ConfigureAwait(false))
                    .Select(entry => new { member = Text(entry.Element), score = entry.Score.ToString("R", CultureInfo.InvariantCulture) }));
                break;
            default:
                throw new InvalidOperationException($"Key '{key}' has a Redis type native import cannot read (for example a stream); narrow the pattern.");
        }
        return fields;
    }

    /// <summary>A JSON object stored as a string becomes its top-level fields; anything else is one "value" field.</summary>
    private static void AddStringValue(Dictionary<string, object> fields, string text)
    {
        if (text.TrimStart().StartsWith('{'))
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                foreach (var property in document.RootElement.EnumerateObject())
                    fields[property.Name] = (property.Value.ValueKind switch
                    {
                        JsonValueKind.String => property.Value.GetString(),
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.Null => null,
                        JsonValueKind.Number when property.Value.TryGetInt64(out var whole) => whole,
                        JsonValueKind.Number when property.Value.TryGetDecimal(out var exact) => exact,
                        _ => (object)property.Value.GetRawText()
                    })!;
                return;
            }
            catch (JsonException) { fields.Clear(); }
        }
        fields["value"] = text;
    }

    private static async Task<ConnectionMultiplexer> ConnectNativeAsync(NativeTarget target, NativeConnection connection, CancellationToken cancellationToken)
    {
        var tlsSetting = (connection.Optional("tls") ?? "true").ToLowerInvariant();
        var tls = tlsSetting switch
        {
            "true" => true,
            "false" when NativeConnectionGuard.AllowPrivate => false,
            _ => throw new NativeConnectionRefusedException("'tls' must be 'true': native import does not send credentials unencrypted.")
        };
        // The host is resolved once, through the guard, and the client connects to that address; SslHost keeps the name for TLS.
        var address = await NativeConnectionGuard.ResolvePinnedAddressAsync(target.Host, cancellationToken).ConfigureAwait(false);
        var options = new ConfigurationOptions
        {
            User = connection.Optional("username"),
            Password = connection.Optional("password"),
            Ssl = tls,
            SslHost = target.Host,
            DefaultDatabase = target.Database,
            AbortOnConnectFail = true,
            ConnectRetry = 0,
            BacklogPolicy = BacklogPolicy.FailFast,
            ConnectTimeout = (int)NativeImportOptions.ConnectTimeout.TotalMilliseconds,
            AsyncTimeout = (int)NativeImportOptions.ReadTimeout.TotalMilliseconds,
            SyncTimeout = (int)NativeImportOptions.ReadTimeout.TotalMilliseconds,
            DefaultVersion = new Version(6, 0),
            TieBreaker = "",
            // Without CLUSTER, SENTINEL, CONFIG and INFO the client cannot discover other nodes, so it only contacts the checked
            // host. SET must be off too: without INFO the client would otherwise write a short-lived key to see whether the
            // server accepts writes.
            CommandMap = CommandMap.Create(new HashSet<string> { "CLUSTER", "SENTINEL", "CONFIG", "INFO", "SET", "SETEX", "PSETEX", "DEL" }, available: false)
        };
        options.EndPoints.Add(new IPEndPoint(address, target.Port));
        return await ConnectionMultiplexer.ConnectAsync(options).ConfigureAwait(false);
    }

    private static bool IsNativeFailure(Exception cause) =>
        cause is RedisException or InvalidOperationException or ArgumentException or FormatException or TimeoutException;

    private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
    {
        var message = connection?.Redact(cause.Message, "password") ?? cause.Message;
        var refused = cause is NativeConnectionRefusedException;
        // The exception object is not attached: a driver error may carry connection details.
        OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
        result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
    }

    private sealed record NativeTarget(string Host, int Port, int Database, string[] Patterns)
    {
        public static NativeTarget Require(NativeConnection? connection) => connection == null
            ? throw new NativeConnectionRefusedException("Redis native import has no configured store: send a connection.")
            : Parse(connection);

        public static NativeTarget Parse(NativeConnection connection)
        {
            connection.RequireOnly(NativeConnectionSettings);
            var host = connection.Require("host").Trim();
            if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
                throw new NativeConnectionRefusedException("'host' must be one host name or IP address.");
            var port = Number(connection, "port", 6379, 1, 65535);
            var database = Number(connection, "database", 0, 0, 1023);
            var patterns = connection.Require("patterns").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal).ToArray();
            if (patterns.Length == 0)
                throw new NativeConnectionRefusedException("'patterns' needs at least one key pattern, for example 'user:*'.");
            if (patterns.Any(pattern => pattern.StartsWith(OasisKeyPrefix, StringComparison.Ordinal)))
                throw new NativeConnectionRefusedException("OASIS's own keys cannot be imported.");
            return new NativeTarget(host, port, database, patterns);
        }

        private static int Number(NativeConnection connection, string key, int fallback, int minimum, int maximum)
        {
            var text = connection.Optional(key);
            if (text == null) return fallback;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < minimum || value > maximum)
                throw new NativeConnectionRefusedException($"'{key}' must be a number from {minimum} to {maximum}.");
            return value;
        }
    }
}
