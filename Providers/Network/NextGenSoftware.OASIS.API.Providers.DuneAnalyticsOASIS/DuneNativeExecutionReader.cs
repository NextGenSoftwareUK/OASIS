#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS;

/// <summary>Reads the immutable rows of one completed Dune execution through a Read-scoped credential.</summary>
public sealed class DuneNativeExecutionReader : INativeDataQueryProvider
{
    private const string Source = "dune-execution-rows";
    private const int MaximumPage = 200;
    private static readonly Uri Origin = new("https://api.dune.com/api/v1/");

    public ProviderType NativeDataProviderType => ProviderType.DuneAnalyticsOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Origin.AbsoluteUri + "execution/" + Capture(connection).ExecutionId;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadPageAsync(client, settings, 0, 1, token);
            return [new NativeDataSource(Source, "Completed Dune execution result rows")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Dune execution source and a page size from 1 to 1000.");
            return ReadPageAsync(client, settings, settings.Offset(continuationToken), Math.Min(pageSize, MaximumPage), token);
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

    private static async Task<NativeRecordPage> ReadPageAsync(HttpClient client, Selection settings, long offset,
        int limit, CancellationToken token)
    {
        var relative = FormattableString.Invariant($"execution/{settings.ExecutionId}/results?offset={offset}&limit={limit}");
        using var response = await client.GetAsync(relative, token);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new NativeConnectionRefusedException("Dune did not authorize the execution result read.");
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = body.RootElement;
        if (root.GetProperty("execution_id").GetString() != settings.ExecutionId ||
            root.GetProperty("state").GetString() != "QUERY_STATE_COMPLETED" ||
            !root.GetProperty("is_execution_finished").GetBoolean())
            throw new InvalidDataException("Dune did not return a completed result for the selected execution.");

        var result = root.GetProperty("result");
        var rows = result.GetProperty("rows");
        var metadata = result.GetProperty("metadata");
        var total = metadata.GetProperty("total_row_count").GetInt64();
        var count = rows.GetArrayLength();
        if (total < 0 || offset > total || count != metadata.GetProperty("row_count").GetInt64() ||
            count > limit || count > total - offset || count == 0 && offset != total)
            throw new InvalidDataException("Dune returned an inconsistent execution page.");

        var records = new List<NativeRecord>(count);
        foreach (var row in rows.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var key = FormattableString.Invariant($"{settings.ExecutionId}:{offset + records.Count}");
            var fields = row.EnumerateObject().ToDictionary(column => column.Name, column => Field(column.Value),
                StringComparer.Ordinal);
            records.Add(new NativeRecord(Source, key, fields));
        }

        var nextOffset = offset + count;
        var next = nextOffset < total ? FormattableString.Invariant($"{settings.ExecutionId}:{nextOffset}") : null;
        if (root.TryGetProperty("next_offset", out var advertised) && advertised.ValueKind != JsonValueKind.Null &&
            (next == null || advertised.GetInt64() != nextOffset))
            throw new InvalidDataException("Dune returned an inconsistent continuation offset.");
        return new NativeRecordPage(records, next);
    }

    private static object Field(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var whole) => whole,
        JsonValueKind.Null => null!,
        _ => value.Clone()
    };

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Selection, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = Origin,
                MaxResponseContentBufferSize = 2 * 1024 * 1024
            };
            client.DefaultRequestHeaders.Add("X-Dune-Api-Key", settings.ApiKey);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Dune execution result read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Dune execution result could not be read.");
        }
    }

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send a Dune Read API key and a completed execution ID.");
        connection.RequireOnly("apiKey", "executionId");
        var apiKey = connection.Require("apiKey");
        var id = connection.Require("executionId").ToUpperInvariant();
        const string alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        if (id.Length != 26 || id[0] is < '0' or > '7' || id.Any(c => !alphabet.Contains(c)))
            throw new NativeConnectionRefusedException("Send a canonical Dune execution ID.");
        if (apiKey.Length > 128 || apiKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw new NativeConnectionRefusedException("Send a valid Dune API key.");
        return new Selection(apiKey, id);
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string ApiKey, string ExecutionId)
    {
        internal long Offset(string? cursor)
        {
            if (cursor is null)
                return 0;
            if (cursor.Length is < 28 or > 46 || !cursor.StartsWith(ExecutionId + ":", StringComparison.Ordinal) ||
                !long.TryParse(cursor.AsSpan(27), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) || offset < 1)
                throw new ArgumentException("The Dune continuation token does not belong to this execution.");
            return offset;
        }
    }
}
