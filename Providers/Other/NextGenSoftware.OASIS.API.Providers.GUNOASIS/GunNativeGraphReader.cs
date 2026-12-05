#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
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

namespace NextGenSoftware.OASIS.API.Providers.GUNOASIS;

/// <summary>Reads exact GUN graph nodes by soul from a caller-supplied relay.</summary>
public sealed class GunNativeGraphReader : INativeDataQueryProvider
{
    private const string Source = "graph-nodes";
    private const int MaxNodes = 16;
    public ProviderType NativeDataProviderType => ProviderType.GUNOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadNodeAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "GUN graph nodes selected by soul")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the graph nodes source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadAttestationAsync(client, settings.Ids[index], token));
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

    private static async Task<NativeRecord> ReadNodeAsync(GunRelayKeyValueBackend backend, string soul, CancellationToken token)
    {
        var node = await backend.ReadNodeAsync(soul, token);
        if (node == null)
            throw new InvalidDataException("The GUN relay did not return the requested graph node.");
        using var document = JsonDocument.Parse(node.ToJsonString());
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["soul"] = soul,
            ["graphJson"] = document.RootElement.GetRawText(),
            ["fieldCount"] = (long)node.Count
        };
        foreach (var field in document.RootElement.EnumerateObject())
        {
            var value = field.Value;
            fields["node." + field.Name] = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString()!,
                JsonValueKind.Number when value.TryGetInt64(out var whole) => whole,
                JsonValueKind.Number => value.GetDouble(),
                JsonValueKind.True or JsonValueKind.False => value.GetBoolean(),
                JsonValueKind.Null => null!,
                JsonValueKind.Object when value.TryGetProperty("#", out var link) &&
                    link.ValueKind == JsonValueKind.String => link.GetString()!,
                _ => value.GetRawText()
            };
        }
        return new NativeRecord(Source, soul, fields);
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, GunRelayKeyValueBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, new GunRelayKeyValueBackend(settings.Endpoint, guardConnection: true), token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The GUN graph read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or WebSocketException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested GUN graph node could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the GUN relay URL and graph souls.");
        connection.RequireOnly("relayUrl", "souls");
        var relayUrl = connection.Require("relayUrl");
        if (!Uri.TryCreate(relayUrl, UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme is "https" or "wss" ||
                (endpoint.Scheme is "http" or "ws" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide a secure GUN relay URL.");
        var socket = GunRelayKeyValueBackend.SocketUri(endpoint.AbsoluteUri);
        var input = connection.Require("souls");
        if (input.Length > MaxNodes * 257)
            throw new ArgumentException("Supply up to 16 comma-separated graph souls.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries);
        if (ids.Length > MaxNodes || ids.Any(id => id.Length is < 1 or > 256 || id.Any(char.IsControl)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated GUN graph souls.");
        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(socket.AbsoluteUri + "|" + string.Join(",", ids))));
        return new Settings(socket, ids, scope);
    }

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
                throw new ArgumentException("The GUN cursor does not belong to this graph selection.");
            return offset;
        }
    }
}
