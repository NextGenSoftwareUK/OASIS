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

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS;

/// <summary>Reads exact confirmed transactions from a caller-supplied Blockscout explorer.</summary>
public sealed class BlockscoutNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "indexed-transactions";
    private const int MaxTransactions = 16;
    public ProviderType NativeDataProviderType => ProviderType.BlockscoutOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadTransactionAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "confirmed Blockscout indexed transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the indexed transactions source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadTransactionAsync(client, settings.Ids[index], token));
            var next = end < settings.Ids.Length ? settings.Scope + ":" + Number(end) : null;
            return new NativeRecordPage(records, next);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit,
            connection, cancellationToken);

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

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, string hash, CancellationToken token)
    {
        using var response = await client.GetAsync("api/v2/transactions/" + hash, token);
        BlockscoutApi.EnsureAnswered(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var row = document.RootElement;
        if (!string.Equals(row.GetProperty("hash").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            row.GetProperty("confirmations").GetInt64() < 12 || row.GetProperty("block_number").GetInt64() <= 0)
            throw new InvalidDataException("Blockscout did not return the exact transaction with at least 12 confirmations.");
        var status = row.GetProperty("status").GetString();
        if (status is not ("ok" or "error"))
            throw new InvalidDataException("Blockscout has not indexed the transaction execution result.");
        var fee = row.GetProperty("fee").GetProperty("value").GetString();
        var value = row.GetProperty("value").GetString();
        if (!IsWei(value) || !IsWei(fee) ||
            !long.TryParse(row.GetProperty("gas_used").GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var gasUsed))
            throw new InvalidDataException("Blockscout returned invalid fee, amount or gas values.");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionHash"] = hash,
            ["blockNumber"] = row.GetProperty("block_number").GetInt64(),
            ["confirmations"] = row.GetProperty("confirmations").GetInt64(),
            ["succeeded"] = status == "ok",
            ["gasUsed"] = gasUsed,
            ["valueWei"] = value!,
            ["feeWei"] = fee!,
            ["fromAddress"] = ReadAddress(row, "from")!,
            ["toAddress"] = ReadAddress(row, "to")!,
            ["timestampUnixSeconds"] = row.GetProperty("timestamp").GetDateTimeOffset().ToUnixTimeSeconds(),
            ["transactionJson"] = row.GetRawText()
        };
        return new NativeRecord(Source, hash, fields);
    }

    private static bool IsWei(string? value) => value is { Length: > 0 and <= 78 } && value.All(char.IsAsciiDigit);

    private static string? ReadAddress(JsonElement row, string field) =>
        row.TryGetProperty(field, out var address) && address.ValueKind == JsonValueKind.Object
            ? address.GetProperty("hash").GetString()?.ToLowerInvariant() : null;

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 256 * 1024
            };
            BlockscoutApi.RequireKey(settings.Endpoint, settings.ApiKey);
            if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                client.DefaultRequestHeaders.Authorization = BlockscoutApi.Authorization(settings.ApiKey);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (BlockscoutRefusedException error)
        {
            // The reader uses the caller's connection, so it names the connection fields rather than DNA.
            return Error<T>("NATIVE_IMPORT_READ_FAILED", error.Message.Split(" Set OASIS.")[0] +
                " Supply apiKey (from https://dev.blockscout.com) and an endpoint such as https://api.blockscout.com/1/ in the connection.");
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Blockscout read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Blockscout indexed transaction could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Blockscout endpoint and transaction hashes.");
        connection.RequireOnly("endpoint", "transactionHashes", "apiKey");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Blockscout explorer endpoint.");
        var input = connection.Require("transactionHashes");
        if (input.Length > MaxTransactions * 67)
            throw new ArgumentException("Supply up to 16 Blockscout transaction hashes.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxTransactions || ids.Any(id => !IsTransactionHash(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte Blockscout transaction hashes.");
        Array.Sort(ids, StringComparer.Ordinal);
        var root = endpoint.AbsoluteUri.TrimEnd('/') + "/";
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "|" + string.Join(",", ids))));
        return new Settings(new Uri(root), connection.Optional("apiKey"), ids, scope);
    }

    private static bool IsTransactionHash(string value) => value.Length == 66 && value.StartsWith("0x", StringComparison.Ordinal) &&
        value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string? ApiKey, string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Blockscout cursor does not belong to this transaction selection.");
            return offset;
        }
    }
}
