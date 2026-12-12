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

namespace NextGenSoftware.OASIS.API.Providers.GoldskyOASIS;

/// <summary>Reads exact native entities from a public Goldsky subgraph.</summary>
public sealed class GoldskyNativeEntityReader : INativeDataQueryProvider
{
    private const string Source = "entities";
    private const int MaxEntities = 16;
    public ProviderType NativeDataProviderType => ProviderType.GoldskyOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.Endpoint.AbsoluteUri + "#" + settings.Entity;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadEntityAsync(client, settings, settings.Ids[0], token);
            return [new NativeDataSource(Source, "native Goldsky subgraph entities")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Goldsky entities source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadEntityAsync(client, settings, settings.Ids[index], token));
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

    private static async Task<NativeRecord> ReadEntityAsync(HttpClient client, Settings settings, string id,
        CancellationToken token)
    {
        using var request = GoldskyPublicSubgraphSource.CreateEntityRequest(settings.Endpoint, settings.Entity,
            settings.Fields, id);
        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var row = GoldskyPublicSubgraphSource.ReadEntity(document.RootElement, settings.Entity, id);
        var fields = new Dictionary<string, object>(StringComparer.Ordinal) { ["id"] = id };
        foreach (var field in settings.Fields)
        {
            var value = row.GetProperty(field);
            fields[field] = (value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => (object?)null,
                JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
                JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
                JsonValueKind.Number => value.GetRawText(),
                _ => throw new InvalidDataException("The selected Goldsky fields must be GraphQL scalars.")
            })!;
        }
        return new NativeRecord(Source, id, fields);
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 256 * 1024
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Goldsky entity read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Goldsky entity could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a public Goldsky subgraph and entity selection.");

        connection.RequireOnly("endpoint", "entity", "fields", "entityIds");
        var url = connection.Require("endpoint");
        if (url.Length > 512 || !Uri.TryCreate(url, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps || endpoint.Host != "api.goldsky.com" ||
            !endpoint.IsDefaultPort || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 ||
            endpoint.Fragment.Length != 0 || !endpoint.AbsolutePath.StartsWith("/api/public/", StringComparison.Ordinal))
            throw new NativeConnectionRefusedException("Provide a public Goldsky HTTPS subgraph endpoint.");

        var entity = connection.Require("entity");
        if (!GoldskyPublicSubgraphSource.Name.IsMatch(entity))
            throw new ArgumentException("Supply a valid Goldsky GraphQL entity name.");
        var fields = ParseSelection(connection.Require("fields"), 16, 64,
            field => field != "id" && GoldskyPublicSubgraphSource.Name.IsMatch(field));
        var ids = ParseSelection(connection.Require("entityIds"), MaxEntities, 128,
            GoldskyPublicSubgraphSource.Id.IsMatch);
        Array.Sort(fields, StringComparer.Ordinal);
        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            endpoint.AbsoluteUri + "|" + entity + "|" + string.Join(",", fields) + "|" + string.Join(",", ids))));
        return new Settings(endpoint, entity, fields, ids, scope);
    }

    private static string[] ParseSelection(string text, int maximum, int fieldLength, Func<string, bool> valid)
    {
        if (text.Length > maximum * (fieldLength + 3))
            throw new ArgumentException("The Goldsky selection exceeds the supported size.");

        var items = text.Split(',', StringSplitOptions.TrimEntries);
        if (items.Length > maximum || items.Any(item => !valid(item)) ||
            items.Distinct(StringComparer.Ordinal).Count() != items.Length)
            throw new ArgumentException("Provide distinct comma-separated GraphQL fields and entity IDs.");
        return items;
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Entity, string[] Fields, string[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Goldsky cursor does not belong to this source selection.");
            return offset;
        }
    }
}
