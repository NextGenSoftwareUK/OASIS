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

namespace NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS;

/// <summary>Reads exact mainnet Endpoint V1 and V2 messages by GUID from LayerZero Scan.</summary>
public sealed class LayerZeroNativeMessageReader(ProviderType provider = ProviderType.LayerZeroV2OASIS) : INativeDataQueryProvider
{
    private const string StargateTokenMessaging = "0x6d6620efa72948c5f68a3c8646d58c00d3f4a980";
    private string Source => NativeDataProviderType == ProviderType.StargateOASIS ? "stargate-scan-messages" : "messages";
    private const int MaxMessages = 16;
    private static readonly Uri Endpoint = new("https://scan.layerzero-api.com/v1/");
    public ProviderType NativeDataProviderType { get; } = provider;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadMessageAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "LayerZero mainnet messages")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the messages source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadMessageAsync(client, settings.Ids[index], token));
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

    private async Task<NativeRecord> ReadMessageAsync(HttpClient client, string guid, CancellationToken token)
    {
        using var response = await client.GetAsync(new Uri(Endpoint, "messages/guid/" + guid), token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var rows = document.RootElement.GetProperty("data");
        if (rows.GetArrayLength() != 1 ||
            !string.Equals(rows[0].GetProperty("guid").GetString(), guid, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("LayerZero Scan did not return the exact requested GUID.");
        var row = rows[0];
        var path = row.GetProperty("pathway");
        var src = path.GetProperty("srcEid").GetInt64();
        var dst = path.GetProperty("dstEid").GetInt64();
        var receiver = path.GetProperty("receiver").GetProperty("address").GetString();
        var correctVersion = NativeDataProviderType switch
        {
            ProviderType.LayerZeroOASIS => src is > 0 and < 10000 && dst is > 0 and < 10000,
            ProviderType.LayerZeroV2OASIS => src is >= 30000 and < 40000 && dst is >= 30000 and < 40000,
            ProviderType.StargateOASIS => src is >= 30000 and < 40000 && dst == 30101 &&
                string.Equals(receiver, StargateTokenMessaging, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (!correctVersion)
            throw new InvalidDataException("The GUID does not resolve to the configured mainnet endpoint or receiver.");

        var nonceValue = path.GetProperty("nonce");
        var nonceText = nonceValue.ValueKind == JsonValueKind.String ? nonceValue.GetString() : nonceValue.GetRawText();
        if (!ulong.TryParse(nonceText, NumberStyles.None, CultureInfo.InvariantCulture, out var nonce))
            throw new InvalidDataException("LayerZero Scan returned an invalid message nonce.");
        var status = row.GetProperty("status").GetProperty("name").GetString();
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["guid"] = guid,
            ["sourceEndpointId"] = src,
            ["destinationEndpointId"] = dst,
            ["nonce"] = nonce.ToString(CultureInfo.InvariantCulture),
            ["sender"] = path.GetProperty("sender").GetProperty("address").GetString()!,
            ["receiver"] = receiver!,
            ["status"] = status!,
            ["delivered"] = status == "DELIVERED",
            ["sourceTransaction"] = ReadTransaction(row, "source")!,
            ["destinationTransaction"] = ReadTransaction(row, "destination")!,
            ["createdAtUnixSeconds"] = row.GetProperty("created").GetDateTimeOffset().ToUnixTimeSeconds(),
            ["messageJson"] = row.GetRawText()
        };
        if (NativeDataProviderType == ProviderType.StargateOASIS)
            fields["StargateMessageId"] = guid;
        return new NativeRecord(Source, guid, fields);
    }

    private static string? ReadTransaction(JsonElement row, string name) =>
        row.TryGetProperty(name, out var chain) && chain.ValueKind == JsonValueKind.Object &&
        chain.TryGetProperty("tx", out var tx) && tx.ValueKind == JsonValueKind.Object &&
        tx.TryGetProperty("txHash", out var hash) ? hash.GetString() : null;

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 512 * 1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("OASIS-NativeData/1.0");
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The LayerZero Scan read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested LayerZero message could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide LayerZero message GUIDs.");
        connection.RequireOnly("messageGuids");
        var input = connection.Require("messageGuids");
        if (input.Length > MaxMessages * 67)
            throw new ArgumentException("Supply up to 16 LayerZero V2 message GUIDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxMessages || ids.Any(id => !IsHex(id, 32)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte LayerZero V2 message GUIDs.");
        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Endpoint.AbsoluteUri + "|" + string.Join(",", ids))));
        return new Settings(ids, scope);
    }

    private static bool IsHex(string value, int bytes) => value.Length == 2 + bytes * 2 &&
        value.StartsWith("0x", StringComparison.Ordinal) && value.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The LayerZero cursor does not belong to this message selection.");
            return offset;
        }
    }
}
