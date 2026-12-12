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

namespace NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS;

/// <summary>Reads a bounded set of exact transactions from an indexed CometBFT consensus node.</summary>
public sealed class CometBftNativeTransactionReader(ProviderType provider) : INativeDataQueryProvider
{
    private const string Source = "committed-transactions";
    private const int MaxHashes = 16;
    private const int MaxPage = 4;
    public ProviderType NativeDataProviderType { get; } = provider;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).ChainId;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, (_, _, _) =>
            Task.FromResult<IReadOnlyList<NativeDataSource>>([new NativeDataSource(Source, "indexed CometBFT transactions")]),
            cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the committed transaction source and a page size from 1 to 1000.");

            var start = settings.ReadOffset(continuationToken);
            var end = Math.Min(settings.Hashes.Length, start + Math.Min(pageSize, MaxPage));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadTransactionAsync(settings, client, settings.Hashes[index], token));

            return new NativeRecordPage(records, end < settings.Hashes.Length ? settings.WriteOffset(end) : null);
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

    private async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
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
            var status = await GetResultAsync(client, "status", token);
            if (status.GetProperty("node_info").GetProperty("network").GetString() != settings.ChainId)
                throw new NativeConnectionRefusedException("The CometBFT node reported a different chain ID.");
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The CometBFT transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException
            or HttpRequestException or JsonException or InvalidDataException or IOException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested CometBFT transaction could not be read.");
        }
    }

    private static async Task<NativeRecord> ReadTransactionAsync(Settings settings, HttpClient client, string hash, CancellationToken token)
    {
        var result = await GetResultAsync(client, "tx?hash=0x" + hash + "&prove=false", token);
        var encoded = result.GetProperty("tx").GetString() ?? throw new InvalidDataException();
        var computed = Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(encoded)));
        if (!string.Equals(result.GetProperty("hash").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(computed, hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Transaction bytes do not match the requested hash.");

        var execution = result.GetProperty("tx_result");
        return new NativeRecord(Source, hash, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionHash"] = hash,
            ["chainId"] = settings.ChainId,
            ["height"] = ReadNumber(result.GetProperty("height"), 1),
            ["transactionIndex"] = ReadNumber(result.GetProperty("index"), 0),
            ["resultCode"] = ReadNumber(execution.GetProperty("code"), 0),
            ["gasWanted"] = ReadNumber(execution.GetProperty("gas_wanted"), long.MinValue),
            ["gasUsed"] = ReadNumber(execution.GetProperty("gas_used"), long.MinValue),
            ["executionResultJson"] = execution.GetRawText(),
            ["transactionBase64"] = encoded
        });
    }

    private static long ReadNumber(JsonElement value, long minimum)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) || number < minimum)
            throw new InvalidDataException("The node returned an invalid transaction number.");
        return number;
    }

    private static async Task<JsonElement> GetResultAsync(HttpClient client, string path, CancellationToken token)
    {
        using var response = await client.GetAsync(path, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (body.RootElement.TryGetProperty("error", out _) || !body.RootElement.TryGetProperty("result", out var result))
            throw new InvalidDataException("The CometBFT node did not return a transaction result.");
        return result.Clone();
    }

    private Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the consensus RPC, chain ID and transaction hashes.");
        connection.RequireOnly("rpcUrl", "chainId", "transactionHashes");
        if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide a trusted HTTPS CometBFT RPC base URL.");

        var chain = connection.Require("chainId");
        var expectedChain = NativeDataProviderType switch
        {
            ProviderType.CosmosBlockChainOASIS => "cosmoshub-4",
            ProviderType.CelestiaOASIS => "celestia",
            ProviderType.AkashOASIS => "akashnet-2",
            ProviderType.AxelarOASIS => "axelar-dojo-1",
            _ => throw new NativeConnectionRefusedException("Select Cosmos Hub or Celestia.")
        };
        if (chain != expectedChain)
            throw new NativeConnectionRefusedException("The chain ID does not match the selected provider.");

        var input = connection.Require("transactionHashes");
        if (input.Length > MaxHashes * 67)
            throw new ArgumentException("Supply at most 16 transaction hashes.");
        var hashes = input.Split(',', StringSplitOptions.TrimEntries)
            .Select(hash => (hash.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? hash[2..] : hash).ToLowerInvariant())
            .ToArray();
        if (hashes.Length > MaxHashes || hashes.Any(hash => hash.Length != 64 || !hash.All(Uri.IsHexDigit)) ||
            hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte transaction hashes.");
        Array.Sort(hashes, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chain + "|" + string.Join(",", hashes))));
        return new Settings(new Uri(endpoint.AbsoluteUri.TrimEnd('/') + "/"), chain, hashes, scope);
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string ChainId, string[] Hashes, string Scope)
    {
        internal string WriteOffset(int offset) => Scope + ":" + offset.ToString(CultureInfo.InvariantCulture);

        internal int ReadOffset(string? token)
        {
            if (token == null)
                return 0;
            if (token.Length is < 66 or > 67 || !token.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(token.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Hashes.Length)
                throw new ArgumentException("The continuation token does not belong to this transaction selection.");
            return offset;
        }
    }
}
