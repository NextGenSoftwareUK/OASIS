#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Numerics;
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

namespace NextGenSoftware.OASIS.API.Providers.StarknetOASIS;

/// <summary>Reads exact L1-settled Starknet ledger transactions from the caller's RPC endpoint.</summary>
public sealed class StarknetNativeReceiptReader : INativeDataQueryProvider
{
    private const string Source = "l1-settled-transactions";
    private const int MaxHashes = 16;
    public ProviderType NativeDataProviderType => ProviderType.StarknetOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).ChainId;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, (_, _, _) =>
            Task.FromResult<IReadOnlyList<NativeDataSource>>([new NativeDataSource(Source, "L1-settled Starknet transactions")]),
            cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the L1-settled transactions source and a page size from 1 to 1000.");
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
        var receipt = await RpcAsync(client, "starknet_getTransactionReceipt", [hash], token);
        if (NormalizeFelt(receipt.GetProperty("transaction_hash").GetString()!) != hash ||
            receipt.GetProperty("finality_status").GetString() != "ACCEPTED_ON_L1")
            throw new InvalidDataException("The node did not return the requested L1-settled Starknet receipt.");

        var fee = receipt.GetProperty("actual_fee");
        var feeHex = NormalizeFelt(fee.GetProperty("amount").GetString()!);
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionHash"] = hash,
            ["blockHash"] = NormalizeFelt(receipt.GetProperty("block_hash").GetString()!),
            ["blockNumber"] = receipt.GetProperty("block_number").GetInt64(),
            ["executionStatus"] = receipt.GetProperty("execution_status").GetString()!,
            ["transactionType"] = receipt.GetProperty("type").GetString()!,
            ["feeUnit"] = fee.GetProperty("unit").GetString()!,
            ["feeAtomic"] = BigInteger.Parse("0" + feeHex[2..], NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            ["eventCount"] = (long)receipt.GetProperty("events").GetArrayLength(),
            ["receiptJson"] = receipt.GetRawText()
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
            var chain = await RpcAsync(client, "starknet_chainId", [], token);
            if (NormalizeFelt(chain.GetString()!) != NormalizeFelt(settings.ChainId))
                throw new NativeConnectionRefusedException("The Starknet RPC endpoint reported a different chain ID.");
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Starknet transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested L1-settled Starknet transaction could not be read.");
        }
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] parameters, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("", new { jsonrpc = "2.0", id = 1, method, @params = parameters }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (document.RootElement.GetProperty("id").GetInt32() != 1 ||
            document.RootElement.TryGetProperty("error", out _) ||
            !document.RootElement.TryGetProperty("result", out var result))
            throw new InvalidDataException("The Starknet node did not complete the read request.");
        return result.Clone();
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the Starknet RPC endpoint endpoint, chain ID and transaction hashes.");
        connection.RequireOnly("rpcUrl", "chainId", "transactionHashes");
        if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Starknet RPC endpoint endpoint.");

        var chainId = connection.Require("chainId").ToLowerInvariant();
        if (!ValidHash(chainId))
            throw new ArgumentException("Supply a hexadecimal Starknet chain ID.");
        var input = connection.Require("transactionHashes");
        if (input.Length > MaxHashes * 68)
            throw new ArgumentException("Supply up to 16 Starknet transaction hashes.");
        var hashes = input.Split(',', StringSplitOptions.TrimEntries).Select(NormalizeFelt).ToArray();
        if (hashes.Length > MaxHashes || hashes.Any(h => !ValidHash(h)) || hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
            throw new ArgumentException("Supply distinct comma-separated Starknet transaction hashes.");
        Array.Sort(hashes, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chainId + "|" + string.Join(",", hashes))));
        return new Settings(endpoint, NormalizeFelt(chainId), hashes, scope);
    }

    private static bool ValidHash(string? hash) => hash is { Length: >= 3 and <= 66 } &&
        hash.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && hash.Skip(2).All(Uri.IsHexDigit);

    private static string NormalizeFelt(string value)
    {
        if (!ValidHash(value))
            throw new ArgumentException("Expected a hexadecimal Starknet field element.");
        var felt = value[2..].TrimStart('0').ToLowerInvariant();
        return "0x" + (felt.Length == 0 ? "0" : felt);
    }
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
                throw new ArgumentException("The Starknet cursor does not belong to this transaction selection.");
            return offset;
        }
    }
}
