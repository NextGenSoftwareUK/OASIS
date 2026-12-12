#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.TONOASIS;

/// <summary>Reads finalized transaction rows for one TON account within a fixed logical time window.</summary>
public sealed class TonNativeTransactionReader : INativeDataQueryProvider
{
    private const int MaxPage = 250;
    public ProviderType NativeDataProviderType => ProviderType.TONOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri + "transactions?account=" + Uri.EscapeDataString(settings.Account);
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(settings.Account, "finalized TON account transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, (settings, client, token) =>
        {
            if (sourceName != settings.Account || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the supplied TON account and a page size from 1 to 1000.");
            return ReadPageAsync(settings, client, continuationToken, pageSize, token);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)],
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

    private static async Task<NativeRecordPage> ReadPageAsync(Settings settings, HttpClient client,
        string? cursor, int requested, CancellationToken token)
    {
        var start = settings.ReadStart(cursor);
        var take = Math.Min(requested, MaxPage);
        var path = "transactions?account=" + Uri.EscapeDataString(settings.Account) + "&sort=asc&limit=" + Number(take + 1) +
            "&start_lt=" + Number(start) + "&end_lt=" + Number(settings.End);
        using var response = await client.GetAsync(path, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var transactions = body.RootElement.GetProperty("transactions");
        if (transactions.GetArrayLength() > take + 1)
            throw new InvalidDataException("The indexer exceeded the requested page size.");

        var records = new List<NativeRecord>();
        var last = start - 1;
        var more = false;
        foreach (var tx in transactions.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var lt = ReadLong(tx.GetProperty("lt"));
            if (lt <= last || lt > settings.End ||
                !string.Equals(tx.GetProperty("account").GetString(), settings.Account, StringComparison.OrdinalIgnoreCase) ||
                tx.GetProperty("emulated").GetBoolean() || tx.GetProperty("finality").GetString() != "finalized")
                throw new InvalidDataException("The indexer returned an unordered, out-of-scope, or unfinalized transaction.");
            if (records.Count == take)
            {
                more = true;
                break;
            }

            var bytes = Convert.FromBase64String(tx.GetProperty("hash").GetString()!);
            if (bytes.Length != 32)
                throw new InvalidDataException("The indexer returned an invalid TON transaction hash.");
            var hash = Convert.ToHexString(bytes).ToLowerInvariant();
            records.Add(new NativeRecord(settings.Account, hash, new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["transactionHash"] = hash,
                ["account"] = settings.Account,
                ["logicalTime"] = lt,
                ["timestampUnixSeconds"] = ReadLong(tx.GetProperty("now")),
                ["masterchainSequence"] = ReadLong(tx.GetProperty("mc_block_seqno")),
                ["totalFeesNanoTon"] = ReadLong(tx.GetProperty("total_fees")),
                ["initialStatus"] = tx.GetProperty("orig_status").GetString()!,
                ["finalStatus"] = tx.GetProperty("end_status").GetString()!,
                ["transactionJson"] = tx.GetRawText()
            }));
            last = lt;
        }
        return new NativeRecordPage(records, more ? settings.Scope + ":" + Number(last) : null);
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 12 * 1024 * 1024
            };
            if (settings.ApiKey != null)
                client.DefaultRequestHeaders.Add("X-API-Key", settings.ApiKey);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The TON transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException or
            HttpRequestException or JsonException or InvalidDataException or IOException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The finalized TON transactions could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the TON Center endpoint, account and logical time bounds.");
        connection.RequireOnly("endpoint", "account", "fromLt", "toLt", "apiKey");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS TON Center v3 endpoint.");

        var account = connection.Require("account").ToLowerInvariant();
        var parts = account.Split(':');
        if (parts.Length != 2 || parts[0] is not ("0" or "-1") || parts[1].Length != 64 || !parts[1].All(Uri.IsHexDigit))
            throw new ArgumentException("Supply one raw TON account address as workchain:hex.");
        var from = ParseLong(connection.Require("fromLt"));
        var end = ParseLong(connection.Require("toLt"));
        if (from < 1 || end < from || end - from > 1_000_000_000)
            throw new ArgumentException("Supply a positive logical time window of at most one billion units.");

        var root = endpoint.AbsoluteUri.TrimEnd('/');
        if (!endpoint.AbsolutePath.TrimEnd('/').EndsWith("/api/v3", StringComparison.Ordinal))
            root += "/api/v3";
        var normalized = new Uri(root + "/");
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "|" + account + "|" + Number(from) + "|" + Number(end))));
        return new Settings(normalized, account, from, end, connection.Optional("apiKey"), scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static long ReadLong(JsonElement number) =>
        ParseLong(number.ValueKind == JsonValueKind.String ? number.GetString() : number.GetRawText());

    private static long ParseLong(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed :
            throw new InvalidDataException("The TON logical time or numeric metadata is invalid.");

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Account, long Start, long End, string? ApiKey, string Scope)
    {
        internal long ReadStart(string? cursor)
        {
            if (cursor == null)
                return Start;
            if (cursor.Length is < 66 or > 84 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal))
                throw new ArgumentException("The TON cursor does not belong to this account window.");
            var after = ParseLong(cursor[65..]);
            if (after < Start || after >= End)
                throw new ArgumentException("The TON cursor falls outside this account window.");
            return after + 1;
        }
    }
}
