#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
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

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS;

/// <summary>Reads exact public Aztec testnet block metadata.</summary>
public sealed class AztecNativeBlockReader : INativeDataQueryProvider
{
    internal const string Source = "aztec-testnet-blocks";
    private static readonly Uri Endpoint = new("https://aztec-testnet.drpc.org");
    private const string FirstBlockHash = "0x05dee366ced2a6b3c60d95043bb18fdf1abb2e2047833f24fdc23c5b1fb8f554";
    private const string SepoliaChainId = "0x0000000000000000000000000000000000000000000000000000000000aa36a7";

    public ProviderType NativeDataProviderType => ProviderType.AztecOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await ReadAnchorAsync(reader, token);
            return [new NativeDataSource(Source, "public Aztec testnet block metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Aztec testnet block source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Heights.Length, start + pageSize);
            var firstBlock = await ReadAnchorAsync(reader, token);
            var finalized = (await RpcAsync(reader, "aztec_getBlockNumber", ["finalized"], token)).GetUInt32();
            if (settings.Heights[end - 1] > finalized)
                throw new InvalidDataException("The selected Aztec block is beyond the finalized tip.");

            var records = new List<NativeRecord>(end - start);
            foreach (var height in settings.Heights[start..end])
            {
                var block = height == 1 ? firstBlock : await ReadBlockAsync(reader, height, token);
                var key = Number(height);
                var header = block.GetProperty("header");
                var globals = header.GetProperty("globalVariables");
                if (!long.TryParse(globals.GetProperty("timestamp").GetString(), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var timestamp) || timestamp <= 0)
                    throw new InvalidDataException("Aztec returned an invalid block timestamp.");

                records.Add(new NativeRecord(Source, key, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["name"] = $"Aztec block {key}",
                    ["AztecBlockHeight"] = key,
                    ["AztecBlockHash"] = Hash(block.GetProperty("blockHash")),
                    ["AztecArchiveRoot"] = Hash(block.GetProperty("archive").GetProperty("root")),
                    ["AztecTimestampUnix"] = timestamp,
                    ["AztecCheckpointNumber"] = block.GetProperty("checkpointNumber").GetUInt32()
                }));
            }
            var next = end < settings.Heights.Length ? settings.Scope + ":" + Number(end) : null;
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

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var reader = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 128 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Aztec testnet block read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Aztec testnet block could not be read.");
        }
    }

    private static async Task<JsonElement> ReadAnchorAsync(HttpClient client, CancellationToken token)
    {
        var first = await ReadBlockAsync(client, 1, token);
        if (Hash(first.GetProperty("blockHash")) != FirstBlockHash)
            throw new InvalidDataException("Aztec testnet first block does not match the reviewed rollup.");
        return first;
    }

    private static async Task<JsonElement> ReadBlockAsync(HttpClient client, uint height, CancellationToken token)
    {
        var block = await RpcAsync(client, "aztec_getBlockData", [height], token);
        var globals = block.GetProperty("header").GetProperty("globalVariables");
        if (globals.GetProperty("blockNumber").GetUInt32() != height ||
            globals.GetProperty("chainId").GetString() != SepoliaChainId)
            throw new InvalidDataException("Aztec returned a block outside the selected testnet position.");
        return block;
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] parameters, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync(Endpoint,
            new { jsonrpc = "2.0", id = 1, method, @params = parameters }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        if (root.GetProperty("jsonrpc").GetString() != "2.0" || root.GetProperty("id").GetInt32() != 1 ||
            root.TryGetProperty("error", out _) || !root.TryGetProperty("result", out var result) ||
            result.ValueKind == JsonValueKind.Null)
            throw new InvalidDataException("Aztec returned no matching JSON-RPC result.");
        return result.Clone();
    }

    private static string Hash(JsonElement element)
    {
        var value = element.GetString();
        if (value is null || value.Length != 66 || !value.StartsWith("0x", StringComparison.Ordinal) ||
            !value[2..].All(Uri.IsHexDigit))
            throw new InvalidDataException("Aztec returned an invalid block hash or archive root.");
        return value.ToLowerInvariant();
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide exact positive Aztec testnet block heights.");
        connection.RequireOnly("heights");
        var raw = connection.Require("heights");
        if (raw.Length > 100)
            throw new NativeConnectionRefusedException("Provide up to eight positive block heights.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Provide up to eight positive block heights.");
        var ids = new uint[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (!uint.TryParse(entries[index], NumberStyles.None, CultureInfo.InvariantCulture, out ids[index]) || ids[index] == 0)
                throw new NativeConnectionRefusedException("Block heights must be positive decimal integers.");
        }
        if (ids.Distinct().Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose distinct block heights.");
        Array.Sort(ids);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture))))));
        return new Settings(ids, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(uint[] Heights, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Heights.Length)
                throw new ArgumentException("The Aztec testnet cursor does not belong to this source selection.");
            return offset;
        }
    }
}
