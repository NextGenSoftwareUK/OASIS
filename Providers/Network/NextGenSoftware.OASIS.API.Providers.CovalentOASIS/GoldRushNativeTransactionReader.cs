#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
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

namespace NextGenSoftware.OASIS.API.Providers.CovalentOASIS;

/// <summary>Reads exact indexed Ethereum mainnet transactions using a caller's GoldRush Foundational API credential.</summary>
public sealed class GoldRushNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "goldrush-ethereum-transactions";
    private const string Chain = "eth-mainnet";
    private static readonly Uri Origin = new("https://api.covalenthq.com/v1/");

    public ProviderType NativeDataProviderType => ProviderType.CovalentOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Origin.AbsoluteUri + Chain;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadTransactionAsync(client, settings.Hashes[0], token);
            return [new NativeDataSource(Source, "Ethereum transactions indexed by GoldRush")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the GoldRush transaction source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Hashes.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var hash in settings.Hashes[start..end])
                records.Add(await ReadTransactionAsync(client, hash, token));

            var next = end < settings.Hashes.Length ? FormattableString.Invariant($"{settings.Scope}:{end}") : null;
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
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID",
                "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, string hash, CancellationToken token)
    {
        using var reply = await client.GetAsync($"{Chain}/transaction_v2/{hash}/?no-logs=true", token);
        if (reply.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            throw new NativeConnectionRefusedException("GoldRush did not authorize the transaction read.");
        reply.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await reply.Content.ReadAsByteArrayAsync(token));
        var root = body.RootElement;
        if (root.GetProperty("error").GetBoolean())
            throw new InvalidDataException("GoldRush returned an unsuccessful result.");

        var data = root.GetProperty("data");
        var items = data.GetProperty("items");
        if (data.GetProperty("chain_name").GetString() != Chain ||
            data.GetProperty("chain_id").GetInt64() != 1 || items.GetArrayLength() != 1)
            throw new InvalidDataException("GoldRush did not return a single Ethereum transaction.");

        var row = items[0];
        var blockHash = row.GetProperty("block_hash").GetString();
        var blockHeight = row.GetProperty("block_height").GetInt64();
        var value = row.GetProperty("value").GetString();
        if (!string.Equals(row.GetProperty("tx_hash").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            !IsHash(blockHash) || blockHeight <= 0 || value is null || value.Length > 78 ||
            !BigInteger.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ||
            amount.GetBitLength() > 256)
            throw new InvalidDataException("GoldRush returned unexpected transaction metadata.");

        return new NativeRecord(Source, hash, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = hash,
            ["GoldRushTransactionHash"] = hash,
            ["GoldRushBlockHeight"] = blockHeight,
            ["GoldRushBlockHash"] = blockHash!.ToLowerInvariant(),
            ["GoldRushSuccessful"] = row.GetProperty("successful").GetBoolean(),
            ["GoldRushValueWei"] = amount.ToString(CultureInfo.InvariantCulture)
        });
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Selection, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = Origin,
                MaxResponseContentBufferSize = 256 * 1024
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The GoldRush transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested GoldRush transaction could not be read.");
        }
    }

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send the GoldRush API key and exact Ethereum transaction hashes.");
        connection.RequireOnly("apiKey", "transactionHashes");
        var apiKey = connection.Require("apiKey");
        if (apiKey.Length > 128 || apiKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw new NativeConnectionRefusedException("Send a valid GoldRush API key.");
        var raw = connection.Require("transactionHashes");
        if (raw.Length > 600)
            throw new NativeConnectionRefusedException("Choose up to eight Ethereum transaction hashes.");
        var hashes = raw.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
        if (hashes.Length is < 1 or > 8 || hashes.Any(hash => !IsHash(hash)) ||
            hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
            throw new NativeConnectionRefusedException("Choose one to eight distinct Ethereum transaction hashes.");

        Array.Sort(hashes, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(',', hashes))));
        return new Selection(apiKey, hashes, scope);
    }

    private static bool IsHash(string? value) => value is { Length: 66 } &&
        value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && value.Skip(2).All(Uri.IsHexDigit);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string ApiKey, string[] Hashes, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor is null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset < 1 || offset >= Hashes.Length)
                throw new ArgumentException("The transaction cursor does not belong to this selection.");
            return offset;
        }
    }
}
