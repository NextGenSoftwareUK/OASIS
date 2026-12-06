#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.HashgraphOASIS;

/// <summary>Reads Hedera mirror transactions from a caller-selected account and consensus interval.</summary>
public sealed class HederaNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "account-transactions";
    private static readonly Regex AccountId = new(@"\A[0-9]{1,19}\.[0-9]{1,19}\.[0-9]{1,19}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Timestamp = new(@"\A[0-9]{1,10}\.[0-9]{1,9}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.HashgraphOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).Endpoint.GetLeftPart(UriPartial.Authority);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            _ = await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(Source, "Hedera account transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: < 1 or > 20 })
                throw new ArgumentException("Select Hedera account transactions and a valid results page.");
            return ReadPageAsync(settings, client, continuationToken, Math.Min(pageSize, 100), token);
        }, cancellationToken);

    private static async Task<NativeRecordPage> ReadPageAsync(Settings settings, HttpClient client, string? cursor,
        int size, CancellationToken token)
    {
        var lower = cursor == null ? settings.From : ReadTimestamp(cursor);
        if (lower < settings.From || lower > settings.To)
            throw new ArgumentException("The cursor is outside this account interval.");
        var lowerOperator = cursor == null ? "gte:" : "gt:";
        var minimum = Uri.EscapeDataString(lowerOperator + FormatTimestamp(lower));
        var maximum = Uri.EscapeDataString("lte:" + FormatTimestamp(settings.To));
        var query = FormattableString.Invariant(
            $"api/v1/transactions?account.id={settings.Account}&order=asc&limit={size}&timestamp={minimum}&timestamp={maximum}");
        using var response = await client.GetAsync(query, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = body.RootElement;
        var rows = root.GetProperty("transactions");
        if (rows.GetArrayLength() > size)
            throw new InvalidDataException("Hedera returned more transactions than requested.");

        var records = new List<NativeRecord>();
        decimal? previous = null;
        foreach (var row in rows.EnumerateArray())
        {
            var timestamp = ReadTimestamp(row.GetProperty("consensus_timestamp").GetString());
            if (timestamp < lower || timestamp > settings.To || (cursor != null && timestamp == lower) ||
                (previous.HasValue && timestamp <= previous.Value))
                throw new InvalidDataException("Hedera returned unordered or out-of-scope transactions.");

            var nativeKey = FormatTimestamp(timestamp);
            var fields = row.EnumerateObject()
                .ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
            records.Add(new NativeRecord(Source, nativeKey, fields));
            previous = timestamp;
        }

        var hasMore = root.GetProperty("links").GetProperty("next").GetString() != null;
        if (hasMore && records.Count == 0)
            throw new InvalidDataException("Hedera returned an invalid account continuation.");
        return new NativeRecordPage(records, hasMore && previous < settings.To ? records[^1].NativeKey : null);
    }

    private static decimal ReadTimestamp(string? input)
    {
        if (input == null || !Timestamp.IsMatch(input) ||
            !decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var timestamp))
            throw new ArgumentException("Use a consensus timestamp in seconds.nanoseconds form.");
        return timestamp;
    }

    private static string FormatTimestamp(decimal value) =>
        value.ToString("0.000000000", CultureInfo.InvariantCulture);

    private static object ToField(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDouble(out var real) && double.IsFinite(real) => real,
        JsonValueKind.Null => null!,
        _ => value.Clone()
    };

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
            fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                fields, limit, connection, cancellationToken);
        }
        catch (ArgumentException)
        {
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Hedera transaction read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Hedera account interval could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Account, decimal From, decimal To)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Hedera mirror node origin.");

            var account = connection.Require("accountId");
            var from = ReadTimestamp(connection.Require("fromTimestamp"));
            var to = ReadTimestamp(connection.Require("toTimestamp"));
            if (!AccountId.IsMatch(account) || to < from || to - from > 7 * 86400)
                throw new ArgumentException("Provide a numeric Hedera account and an ascending interval of up to seven days.");
            return new Settings(endpoint, account, from, to);
        }
    }
}
