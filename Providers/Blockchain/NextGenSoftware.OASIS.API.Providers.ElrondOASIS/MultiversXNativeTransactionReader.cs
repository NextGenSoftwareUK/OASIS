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

namespace NextGenSoftware.OASIS.API.Providers.ElrondOASIS;

/// <summary>Reads exact notarized MultiversX ledger transactions from the caller's Gateway.</summary>
public sealed class MultiversXNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "notarized-transactions";
    private const int MaxHashes = 16;
    public ProviderType NativeDataProviderType => ProviderType.ElrondOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).ChainId;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, (_, _, _) =>
            Task.FromResult<IReadOnlyList<NativeDataSource>>([new NativeDataSource(Source, "notarized MultiversX transactions")]),
            cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the notarized transactions source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Hashes.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadTransactionAsync(client, settings.Hashes[index], token));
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

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, string hash, CancellationToken token)
    {
        var data = await GetDataAsync(client, "transaction/" + hash + "?withResults=true", token);
        var tx = data.GetProperty("transaction");
        var status = tx.GetProperty("status").GetString();
        var sourceMeta = tx.GetProperty("notarizedAtSourceInMetaNonce").GetInt64();
        var destinationMeta = tx.GetProperty("notarizedAtDestinationInMetaNonce").GetInt64();
        var blockHash = tx.GetProperty("blockHash").GetString();
        if (!string.Equals(tx.GetProperty("hash").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            status is not ("success" or "fail" or "invalid") ||
            sourceMeta < 1 || destinationMeta < 1 || !ValidHash(blockHash))
            throw new InvalidDataException("The Gateway returned a different or unnotarized transaction.");
        var value = tx.GetProperty("value").GetString();
        if (string.IsNullOrEmpty(value) || value.Any(ch => !char.IsAsciiDigit(ch)))
            throw new InvalidDataException("The Gateway returned an invalid atomic amount.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionHash"] = hash, ["status"] = status, ["blockHash"] = blockHash!.ToLowerInvariant(),
            ["nonce"] = tx.GetProperty("nonce").GetInt64(), ["round"] = tx.GetProperty("round").GetInt64(),
            ["epoch"] = tx.GetProperty("epoch").GetInt64(), ["gasUsed"] = tx.GetProperty("gasUsed").GetInt64(),
            ["sourceShard"] = tx.GetProperty("sourceShard").GetInt64(),
            ["destinationShard"] = tx.GetProperty("destinationShard").GetInt64(),
            ["sourceMetachainNonce"] = sourceMeta, ["destinationMetachainNonce"] = destinationMeta,
            ["sender"] = tx.GetProperty("sender").GetString()!, ["receiver"] = tx.GetProperty("receiver").GetString()!,
            ["valueAtomic"] = value, ["transactionJson"] = tx.GetRawText()
        };
        return new NativeRecord(Source, hash, fields);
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
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            var network = await GetDataAsync(client, "network/config", token);
            if (network.GetProperty("config").GetProperty("erd_chain_id").GetString() != settings.ChainId)
                throw new NativeConnectionRefusedException("The MultiversX Gateway reported a different chain ID.");
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The MultiversX transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested notarized MultiversX transaction could not be read.");
        }
    }

    private static async Task<JsonElement> GetDataAsync(HttpClient client, string path, CancellationToken token)
    {
        using var response = await client.GetAsync(path, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (document.RootElement.GetProperty("code").GetString() != "successful")
            throw new InvalidDataException("The MultiversX Gateway did not complete the read request.");
        return document.RootElement.GetProperty("data").Clone();
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the MultiversX Gateway endpoint, chain ID and transaction hashes.");
        connection.RequireOnly("endpoint", "chainId", "transactionHashes");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS MultiversX Gateway endpoint.");

        var chainId = connection.Require("chainId");
        if (chainId.Length is < 1 or > 32 || chainId.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-'))
            throw new ArgumentException("Supply the MultiversX Gateway chain ID.");
        var input = connection.Require("transactionHashes");
        if (input.Length > MaxHashes * 65)
            throw new ArgumentException("Supply up to 16 MultiversX transaction hashes.");
        var hashes = input.Split(',', StringSplitOptions.TrimEntries).Select(h => h.ToLowerInvariant()).ToArray();
        if (hashes.Length > MaxHashes || hashes.Any(h => !ValidHash(h)) || hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte transaction hashes.");
        Array.Sort(hashes, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chainId + "|" + string.Join(",", hashes))));
        return new Settings(new Uri(endpoint.AbsoluteUri.TrimEnd('/') + "/"), chainId, hashes, scope);
    }

    private static bool ValidHash(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string ChainId, string[] Hashes, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Hashes.Length)
                throw new ArgumentException("The MultiversX cursor does not belong to this transaction selection.");
            return offset;
        }
    }
}
