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

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS;

/// <summary>Reads exact irreversible Vaulta and Telos blocks from their native Antelope APIs.</summary>
public sealed class AntelopeNativeBlockReader(ProviderType provider) : INativeDataQueryProvider
{
    private const string Source = "irreversible-blocks";
    private const int MaxBlocks = 16;
    public ProviderType NativeDataProviderType { get; } = provider;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri + "#" + ExpectedChain();
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            var finalHeight = await ReadIrreversibleHeightAsync(client, token);
            await ReadBlockAsync(client, finalHeight, settings.Ids[0], token);
            return [new NativeDataSource(Source, "native Antelope irreversible blocks")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the irreversible blocks source and a page size from 1 to 1000.");
            var finalHeight = await ReadIrreversibleHeightAsync(client, token);
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadBlockAsync(client, finalHeight, settings.Ids[index], token));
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

    private async Task<long> ReadIrreversibleHeightAsync(HttpClient client, CancellationToken token)
    {
        var info = await ReadJsonAsync(client, "get_info", new { }, token);
        if (info.GetProperty("chain_id").GetString() != ExpectedChain())
            throw new NativeConnectionRefusedException("The Antelope RPC chain ID does not match this provider.");
        return info.GetProperty("last_irreversible_block_num").GetInt64();
    }

    private string ExpectedChain() => NativeDataProviderType switch
    {
        ProviderType.EOSIOOASIS => "aca376f206b8fc25a6ed44dbdc66547c36c6c33e3a119ffbeaef943642f0e906",
        ProviderType.TelosOASIS => "4667b205c6838ef70ff7988f6e8257e8be0e1284a2f59699054a018f743b1d11",
        _ => throw new NativeConnectionRefusedException("Provide a supported Antelope network.")
    };

    private static async Task<NativeRecord> ReadBlockAsync(HttpClient client, long finalHeight, string id, CancellationToken token)
    {
        var height = uint.Parse(id.AsSpan(0, 8), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        if (height == 0 || height > finalHeight)
            throw new InvalidDataException("The requested block is newer than the node's last irreversible block.");
        var block = await ReadJsonAsync(client, "get_block", new { block_num_or_id = id }, token);
        if (!string.Equals(block.GetProperty("id").GetString(), id, StringComparison.OrdinalIgnoreCase) ||
            block.GetProperty("block_num").GetInt64() != height)
            throw new InvalidDataException("The Antelope node returned a different block.");
        var receipts = block.GetProperty("transactions");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["blockId"] = id,
            ["height"] = (long)height,
            ["producer"] = block.GetProperty("producer").GetString()!,
            ["previousBlockId"] = block.GetProperty("previous").GetString()!,
            ["timestampUtc"] = block.GetProperty("timestamp").GetString()!,
            ["scheduleVersion"] = block.GetProperty("schedule_version").GetInt64(),
            ["transactionCount"] = (long)receipts.GetArrayLength(),
            ["executedTransactionCount"] = (long)receipts.EnumerateArray().Count(row => row.GetProperty("status").GetString() == "executed"),
            ["blockJson"] = block.GetRawText()
        };
        return new NativeRecord(Source, id, fields);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpClient client, string method, object arguments, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("v1/chain/" + method, arguments, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return document.RootElement.Clone();
    }

    private async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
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
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Antelope RPC read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Antelope irreversible block could not be read.");
        }
    }

    private Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide an Antelope endpoint and irreversible block IDs.");
        connection.RequireOnly("endpoint", "blockIds");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Antelope chain endpoint.");
        var input = connection.Require("blockIds");
        if (input.Length > MaxBlocks * 65)
            throw new ArgumentException("Supply up to 16 Antelope block IDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxBlocks || ids.Any(id => !IsBlockId(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte Antelope block IDs.");
        Array.Sort(ids, StringComparer.Ordinal);
        var root = endpoint.AbsoluteUri.TrimEnd('/') + "/";
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "|" + ExpectedChain() + "|" + string.Join(",", ids))));
        return new Settings(new Uri(root), ids, scope);
    }

    private static bool IsBlockId(string value) => value.Length == 64 &&
        value.AsSpan().IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Antelope cursor does not belong to this block selection.");
            return offset;
        }
    }
}
