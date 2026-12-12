#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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

namespace NextGenSoftware.OASIS.API.Providers.CardanoOASIS;

/// <summary>Reads exact confirmed Cardano ledger transactions from the caller's Koios endpoint.</summary>
public sealed class CardanoNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "confirmed-transactions";
    private const int MaxHashes = 16;
    private const int Confirmations = 15;
    public ProviderType NativeDataProviderType => ProviderType.CardanoOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Number(Capture(connection).NetworkMagic);
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, (_, _, _) =>
            Task.FromResult<IReadOnlyList<NativeDataSource>>([new NativeDataSource(Source, "confirmed Cardano transactions")]),
            cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the confirmed transactions source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Hashes.Length, start + Math.Min(pageSize, 4));
            var hashes = settings.Hashes[start..end];
            var tip = await ReadAsync(client, "tip", null, token);
            var head = tip.EnumerateArray().Single().GetProperty("block_height").GetInt64();
            var rows = await ReadAsync(client, "tx_info", new { _tx_hashes = hashes, _inputs = true, _metadata = true, _assets = true }, token);
            var byHash = new Dictionary<string, NativeRecord>(StringComparer.Ordinal);
            foreach (var row in rows.EnumerateArray())
            {
                var record = CaptureTransaction(row, head);
                if (!hashes.Contains(record.NativeKey, StringComparer.Ordinal) || !byHash.TryAdd(record.NativeKey, record))
                    throw new InvalidDataException("Koios returned an unexpected or duplicate transaction.");
            }
            if (byHash.Count != hashes.Length)
                throw new InvalidDataException("Koios did not return all requested confirmed transactions.");
            var records = hashes.Select(hash => byHash[hash]).ToArray();
            var next = end < settings.Hashes.Length ? settings.Scope + ":" + Number(end) : null;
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

    private static NativeRecord CaptureTransaction(JsonElement tx, long head)
    {
        var hash = tx.GetProperty("tx_hash").GetString();
        var blockHash = tx.GetProperty("block_hash").GetString();
        var height = tx.GetProperty("block_height").GetInt64();
        if (!ValidHash(hash) || !ValidHash(blockHash) || height < 1 || head < height || head - height + 1 < Confirmations)
            throw new InvalidDataException("The transaction has not reached the required confirmation depth.");
        return new NativeRecord(Source, hash!.ToLowerInvariant(), new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionHash"] = hash.ToLowerInvariant(), ["blockHash"] = blockHash!.ToLowerInvariant(),
            ["blockHeight"] = height, ["blockIndex"] = tx.GetProperty("tx_block_index").GetInt64(),
            ["absoluteSlot"] = tx.GetProperty("absolute_slot").GetInt64(),
            ["timestampUnixSeconds"] = tx.GetProperty("tx_timestamp").GetInt64(),
            ["feeLovelace"] = ReadNumber(tx.GetProperty("fee"), NumberStyles.None),
            ["outputLovelace"] = ReadNumber(tx.GetProperty("total_output"), NumberStyles.None),
            ["depositLovelace"] = ReadNumber(tx.GetProperty("deposit"), NumberStyles.AllowLeadingSign),
            ["transactionJson"] = tx.GetRawText()
        });
    }

    private static long ReadNumber(JsonElement value, NumberStyles style)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        if (!long.TryParse(text, style, CultureInfo.InvariantCulture, out var result))
            throw new InvalidDataException("Koios returned an invalid atomic amount.");
        return result;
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
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            if (settings.ApiToken != null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiToken);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            var genesis = await ReadAsync(client, "genesis", null, token);
            if (ReadNumber(genesis.EnumerateArray().Single().GetProperty("networkmagic"), NumberStyles.None) != settings.NetworkMagic)
                throw new NativeConnectionRefusedException("Koios reported a different Cardano network magic.");
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Cardano transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested confirmed Cardano transaction could not be read.");
        }
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string path, object? request, CancellationToken token)
    {
        using var response = request == null ? await client.GetAsync(path, token) :
            await client.PostAsJsonAsync(path, request, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return document.RootElement.Clone();
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the Cardano Koios endpoint endpoint, network magic and transaction hashes.");
        connection.RequireOnly("endpoint", "networkMagic", "transactionHashes", "apiToken");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Cardano Koios endpoint endpoint.");

        if (!uint.TryParse(connection.Require("networkMagic"), NumberStyles.None, CultureInfo.InvariantCulture, out var magic))
            throw new ArgumentException("Supply the Cardano network magic as a decimal integer.");
        var input = connection.Require("transactionHashes");
        if (input.Length > MaxHashes * 65)
            throw new ArgumentException("Supply up to 16 Cardano transaction hashes.");
        var hashes = input.Split(',', StringSplitOptions.TrimEntries).Select(h => h.ToLowerInvariant()).ToArray();
        if (hashes.Length > MaxHashes || hashes.Any(h => !ValidHash(h)) || hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte transaction hashes.");
        Array.Sort(hashes, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Number(magic) + "|" + string.Join(",", hashes))));
        var root = endpoint.AbsoluteUri.TrimEnd('/');
        if (!endpoint.AbsolutePath.TrimEnd('/').EndsWith("/api/v1", StringComparison.Ordinal))
            root += "/api/v1";
        return new Settings(new Uri(root + "/"), magic, hashes, connection.Optional("apiToken"), scope);
    }

    private static bool ValidHash(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, long NetworkMagic, string[] Hashes, string? ApiToken, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Hashes.Length)
                throw new ArgumentException("The Cardano cursor does not belong to this transaction selection.");
            return offset;
        }
    }
}
