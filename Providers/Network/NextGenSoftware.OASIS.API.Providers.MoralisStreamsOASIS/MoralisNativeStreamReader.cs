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

namespace NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS;

/// <summary>Reads selected EVM stream configurations using a caller's Moralis Streams credential.</summary>
public sealed class MoralisNativeStreamReader : INativeDataQueryProvider
{
    private const string Source = "moralis-evm-streams";
    private static readonly Uri Origin = new("https://api.moralis-streams.com/");

    public ProviderType NativeDataProviderType => ProviderType.MoralisStreamsOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Origin.AbsoluteUri;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadStreamAsync(client, settings.StreamIds[0], token);
            return [new NativeDataSource(Source, "Moralis EVM stream metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Moralis Streams source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.StreamIds.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var hash in settings.StreamIds[start..end])
                records.Add(await ReadStreamAsync(client, hash, token));

            var next = end < settings.StreamIds.Length ? FormattableString.Invariant($"{settings.Scope}:{end}") : null;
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

    private static async Task<NativeRecord> ReadStreamAsync(HttpClient client, string id, CancellationToken token)
    {
        using var response = await client.GetAsync($"streams/evm/{id}", token);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            throw new NativeConnectionRefusedException("Moralis did not authorize the stream read.");
        response.EnsureSuccessStatusCode();
        using var content = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var stream = content.RootElement;
        var status = stream.GetProperty("status").GetString();
        var tag = stream.GetProperty("tag").GetString();
        var chains = stream.GetProperty("chainIds");
        if (!string.Equals(stream.GetProperty("id").GetString(), id, StringComparison.OrdinalIgnoreCase) ||
            status is not { Length: > 0 and <= 64 } || tag is not { Length: <= 256 } ||
            chains.ValueKind != JsonValueKind.Array || chains.GetArrayLength() is < 1 or > 128)
            throw new InvalidDataException("Moralis did not return the selected EVM stream metadata.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = "Moralis stream " + id,
            ["MoralisStreamId"] = id,
            ["MoralisStreamStatus"] = status,
            ["MoralisStreamTag"] = tag,
            ["MoralisStreamChainCount"] = (long)chains.GetArrayLength()
        };
        if (stream.TryGetProperty("includeNativeTxs", out var native) && native.ValueKind is JsonValueKind.True or JsonValueKind.False)
            fields["MoralisStreamIncludesNativeTransactions"] = native.GetBoolean();
        if (stream.TryGetProperty("includeContractLogs", out var logs) && logs.ValueKind is JsonValueKind.True or JsonValueKind.False)
            fields["MoralisStreamIncludesContractLogs"] = logs.GetBoolean();
        return new NativeRecord(Source, id, fields);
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
                MaxResponseContentBufferSize = 128 * 1024
            };
            client.DefaultRequestHeaders.Add("X-API-Key", settings.ApiKey);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Moralis stream read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Moralis stream could not be read.");
        }
    }

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send the Moralis API key and exact EVM stream IDs.");
        connection.RequireOnly("apiKey", "streamIds");
        var apiKey = connection.Require("apiKey");
        if (apiKey.Length > 4096 || apiKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new NativeConnectionRefusedException("Send a valid Moralis API key.");
        var raw = connection.Require("streamIds");
        if (raw.Length > 320)
            throw new NativeConnectionRefusedException("Choose up to eight EVM stream IDs.");
        var ids = raw.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
        if (ids.Length is < 1 or > 8 || ids.Any(id => !IsStreamId(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose one to eight distinct EVM stream IDs.");

        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(',', ids))));
        return new Selection(apiKey, ids, scope);
    }

    private static bool IsStreamId(string value) => Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty;

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string ApiKey, string[] StreamIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor is null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset < 1 || offset >= StreamIds.Length)
                throw new ArgumentException("The stream cursor does not belong to this selection.");
            return offset;
        }
    }
}
