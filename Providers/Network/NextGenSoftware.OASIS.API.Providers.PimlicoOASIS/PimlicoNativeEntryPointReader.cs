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

namespace NextGenSoftware.OASIS.API.Providers.PimlicoOASIS;

/// <summary>Reads supported EntryPoints from Pimlico’s public bundler.</summary>
public sealed class PimlicoNativeEntryPointReader : INativeDataQueryProvider
{
    internal const string Source = PimlicoPublicEntryPointSource.Source;
    public ProviderType NativeDataProviderType => ProviderType.PimlicoOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return PimlicoPublicEntryPointSource.Origin;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await ReadChainAsync(reader, Number(settings.ChainIds[0]), token);
            return [new NativeDataSource(Source, "Pimlico supported EntryPoints")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Pimlico EntryPoint source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.ChainIds.Length, start + pageSize);
            var records = await Task.WhenAll(settings.ChainIds[start..end].Select(id => ReadChainAsync(reader, Number(id), token)));
            var next = end < settings.ChainIds.Length ? settings.Scope + ":" + Number((ulong)end) : null;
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
            { MaxResponseContentBufferSize = 256 * 1024 };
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Pimlico EntryPoint read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Pimlico chain could not be read.");
        }
    }

    private static async Task<NativeRecord> ReadChainAsync(HttpClient client, string chainId, CancellationToken token)
    {
        using var request = PimlicoPublicEntryPointSource.CreateRequest(chainId);
        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(token);
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        if (root.GetProperty("jsonrpc").GetString() != "2.0" || root.GetProperty("id").GetInt32() != 1 ||
            root.TryGetProperty("error", out _))
            throw new InvalidDataException("Pimlico did not return an EntryPoint result.");
        return new NativeRecord(Source, chainId, PimlicoPublicEntryPointSource.ReadEntryPoints(root, chainId));
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide exact positive Pimlico chain IDs.");
        connection.RequireOnly("chainIds");
        var raw = connection.Require("chainIds");
        if (raw.Length > 184)
            throw new NativeConnectionRefusedException("Provide up to eight positive chain IDs.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Provide up to eight positive chain IDs.");
        var ids = new ulong[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (!ulong.TryParse(entries[index], NumberStyles.None, CultureInfo.InvariantCulture, out ids[index]) || ids[index] == 0)
                throw new NativeConnectionRefusedException("Chain IDs must be positive decimal integers.");
        }
        if (ids.Distinct().Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose distinct chain IDs.");
        Array.Sort(ids);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture))))));
        return new Settings(ids, scope);
    }

    private static string Number(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(ulong[] ChainIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= ChainIds.Length)
                throw new ArgumentException("The Pimlico cursor does not belong to this source selection.");
            return offset;
        }
    }
}
