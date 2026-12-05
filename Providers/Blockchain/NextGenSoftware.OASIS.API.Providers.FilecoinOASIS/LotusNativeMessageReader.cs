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

namespace NextGenSoftware.OASIS.API.Providers.FilecoinOASIS;

/// <summary>Reads exact executed Filecoin mainnet messages and receipts from Lotus.</summary>
public sealed class LotusNativeMessageReader : INativeDataQueryProvider
{
    private const string Source = "executed-messages";
    private const int MaxMessages = 16;
    public ProviderType NativeDataProviderType => ProviderType.FilecoinOASIS;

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
            var anchor = await ResolveAnchorAsync(client, settings.Height, token);
            await ReadMessageAsync(client, anchor, settings.Ids[0], token);
            return [new NativeDataSource(Source, "executed Filecoin mainnet messages with bounded receipt lookup")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the executed Filecoin messages source and a page size from 1 to 1000.");
            var anchor = await ResolveAnchorAsync(client, settings.Height, token);
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadMessageAsync(client, anchor, settings.Ids[index], token));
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

    private static async Task<JsonElement> ResolveAnchorAsync(HttpClient client, long height, CancellationToken token)
    {
        var network = await RpcAsync(client, "StateNetworkName", [], token);
        if (network.GetString() != "mainnet")
            throw new NativeConnectionRefusedException("Select a Filecoin mainnet Lotus RPC.");
        var head = await RpcAsync(client, "ChainHead", [], token);
        if (head.GetProperty("Height").GetInt64() - height < 900)
            throw new ArgumentException("The anchor must be at least 900 epochs behind the Filecoin mainnet head.");
        var tipset = await RpcAsync(client, "ChainGetTipSetByHeight", [height, Array.Empty<object>()], token);
        var cids = tipset.GetProperty("Cids");
        if (cids.GetArrayLength() is < 1 or > 32)
            throw new InvalidDataException("Lotus returned an invalid anchor tipset.");
        return cids;
    }

    private static async Task<NativeRecord> ReadMessageAsync(HttpClient client, JsonElement anchor, string cid, CancellationToken token)
    {
        var request = new Dictionary<string, string> { ["/"] = cid };
        var executed = await RpcAsync(client, "StateSearchMsg", [anchor, request, 64, false], token);
        if (ReadCid(executed.GetProperty("Message")) != cid)
            throw new InvalidDataException("Lotus did not return execution of the exact, unreplaced message.");
        var message = await RpcAsync(client, "ChainGetMessage", [request], token);
        // ChainGetMessage returns the unsigned message, even for a signed execution CID.
        var unsignedCid = ReadCid(message.GetProperty("CID"));
        if (unsignedCid == null || !IsMessageCid(unsignedCid))
            throw new InvalidDataException("Lotus returned an invalid unsigned message CID.");
        var receipt = executed.GetProperty("Receipt");
        return new NativeRecord(Source, cid, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["messageCid"] = cid,
            ["unsignedMessageCid"] = unsignedCid,
            ["height"] = executed.GetProperty("Height").GetInt64(),
            ["exitCode"] = receipt.GetProperty("ExitCode").GetInt64(),
            ["gasUsed"] = receipt.GetProperty("GasUsed").GetInt64(),
            ["method"] = message.GetProperty("Method").GetInt64(),
            ["nonce"] = message.GetProperty("Nonce").GetUInt64().ToString(CultureInfo.InvariantCulture),
            ["fromAddress"] = message.GetProperty("From").GetString()!,
            ["toAddress"] = message.GetProperty("To").GetString()!,
            ["valueAttoFil"] = message.GetProperty("Value").GetString()!,
            ["messageJson"] = message.GetRawText(),
            ["receiptJson"] = receipt.GetRawText()
        });
    }

    private static string? ReadCid(JsonElement value) => value.GetProperty("/").GetString();

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] args, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync(client.BaseAddress, new
        {
            jsonrpc = "2.0", id = 1, method = "Filecoin." + method, @params = args
        }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        if (root.TryGetProperty("error", out _) || !root.TryGetProperty("result", out var result) ||
            result.ValueKind == JsonValueKind.Null || root.GetProperty("id").GetInt32() != 1)
            throw new InvalidDataException("The Lotus node did not return the requested RPC result.");
        return result.Clone();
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
                client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", settings.ApiKey);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Lotus read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Lotus message or receipt could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Lotus RPC URL, anchor epoch and message CIDs.");
        connection.RequireOnly("rpcUrl", "anchorHeight", "messageCids", "apiKey");
        if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Lotus JSON-RPC endpoint.");
        if (!long.TryParse(connection.Require("anchorHeight"), NumberStyles.None, CultureInfo.InvariantCulture, out var height) || height <= 0)
            throw new ArgumentException("Supply a positive Filecoin anchor epoch.");
        var input = connection.Require("messageCids");
        if (input.Length > MaxMessages * 63)
            throw new ArgumentException("Supply up to 16 Lotus message CIDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxMessages || ids.Any(id => !IsMessageCid(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated Lotus DAG-CBOR message CIDs.");
        Array.Sort(ids, StringComparer.Ordinal);
        var root = endpoint.AbsoluteUri;
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "|" + Number(height) + "|" + string.Join(",", ids))));
        return new Settings(endpoint, height, connection.Optional("apiKey"), ids, scope);
    }

    private static bool IsMessageCid(string value) => value.Length == 62 && value.StartsWith("bafy2bzace", StringComparison.Ordinal) &&
        value.AsSpan().IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyz234567") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, long Height, string? ApiKey, string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Lotus cursor does not belong to this message selection.");
            return offset;
        }
    }
}
