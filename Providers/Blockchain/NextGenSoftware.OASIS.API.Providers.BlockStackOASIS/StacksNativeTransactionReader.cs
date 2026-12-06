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

namespace NextGenSoftware.OASIS.API.Providers.BlockStackOASIS;

/// <summary>Reads canonical Stacks mainnet transactions anchored to a stable Bitcoin burn height.</summary>
public sealed class StacksNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "indexed-transactions";
    private const int MaxTransactions = 16;
    public ProviderType NativeDataProviderType => ProviderType.BlockStackOASIS;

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
            var stableBurnHeight = await ReadStableBurnHeightAsync(client, token);
            await ReadTransactionAsync(client, stableBurnHeight, settings.Ids[0], token);
            return [new NativeDataSource(Source, "canonical Stacks mainnet transactions with stable Bitcoin anchors")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the indexed transactions source and a page size from 1 to 1000.");
            var stableBurnHeight = await ReadStableBurnHeightAsync(client, token);
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadTransactionAsync(client, stableBurnHeight, settings.Ids[index], token));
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

    private static async Task<long> ReadStableBurnHeightAsync(HttpClient client, CancellationToken token)
    {
        var info = await ReadJsonAsync(client, "v2/info", token);
        if (info.GetProperty("network_id").GetInt64() != 1)
            throw new NativeConnectionRefusedException("Select a Stacks mainnet endpoint.");
        return info.GetProperty("stable_burn_block_height").GetInt64();
    }

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, long stableBurnHeight, string hash, CancellationToken token)
    {
        var row = await ReadJsonAsync(client, "extended/v3/transactions/" + hash, token);
        if (!string.Equals(row.GetProperty("tx_id").GetString(), hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The index did not return the requested Stacks transaction ID.");
        var burn = row.GetProperty("bitcoin_block").GetProperty("height").GetInt64();
        if (burn <= 0 || burn > stableBurnHeight)
            throw new InvalidDataException("The Stacks transaction is newer than the stable Bitcoin burn height.");
        var block = row.GetProperty("block");
        var sender = row.GetProperty("sender");
        var fee = row.GetProperty("fee_rate").GetString();
        if (fee is not { Length: > 0 and <= 20 } || !fee.All(char.IsAsciiDigit))
            throw new InvalidDataException("The index returned an invalid Stacks microSTX fee.");
        return new NativeRecord(Source, hash, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionHash"] = hash,
            ["blockHeight"] = block.GetProperty("height").GetInt64(),
            ["blockHash"] = block.GetProperty("hash").GetString()!,
            ["bitcoinBlockHeight"] = burn,
            ["timestampUnixSeconds"] = block.GetProperty("time").GetInt64(),
            ["sender"] = sender.GetProperty("address").GetString()!,
            ["nonce"] = sender.GetProperty("nonce").GetUInt64().ToString(CultureInfo.InvariantCulture),
            ["feeMicroStx"] = fee,
            ["status"] = row.GetProperty("status").GetString()!,
            ["transactionType"] = row.GetProperty("type").GetString()!,
            ["eventCount"] = row.GetProperty("event_count").GetInt64(),
            ["transactionJson"] = row.GetRawText()
        });
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpClient client, string relative, CancellationToken token)
    {
        using var response = await client.GetAsync(relative, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return document.RootElement.Clone();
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
                MaxResponseContentBufferSize = 256 * 1024
            };
            if (!string.IsNullOrEmpty(settings.ApiKey))
                client.DefaultRequestHeaders.Add("x-api-key", settings.ApiKey);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Stacks read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Stacks transaction could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Stacks API endpoint and transaction hashes.");
        connection.RequireOnly("endpoint", "transactionHashes", "apiKey");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Stacks API endpoint.");
        var input = connection.Require("transactionHashes");
        if (input.Length > MaxTransactions * 67)
            throw new ArgumentException("Supply up to 16 Stacks transaction hashes.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxTransactions || ids.Any(id => !IsTransactionHash(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte Stacks transaction hashes.");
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
                throw new ArgumentException("The Stacks cursor does not belong to this transaction selection.");
            return offset;
        }
    }
}
