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
using Ipfs;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS;

/// <summary>Reads verified public content-addressed blocks from the Pinata gateway.</summary>
public sealed class PinataNativeBlockReader : INativeDataQueryProvider
{
    internal const string Source = PinataPublicBlockQuerySource.Source;
    public ProviderType NativeDataProviderType => ProviderType.PinataOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return PinataPublicBlockQuerySource.Gateway;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await PinataPublicBlockQuerySource.ReadBlockAsync(reader, settings.Blocks[0], token);
            return [new NativeDataSource(Source, "verified public Pinata IPFS blocks")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Pinata IPFS block source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Blocks.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var block in settings.Blocks[start..end])
                records.Add(await PinataPublicBlockQuerySource.ReadBlockAsync(reader, block, token));
            var next = end < settings.Blocks.Length ? settings.Scope + ":" + Number(end) : null;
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
            using var reader = PinataPublicBlockQuerySource.CreateReadClient();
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Pinata IPFS block read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Pinata IPFS block could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide one to three public Pinata IPFS block CIDs.");
        connection.RequireOnly("cids");
        var raw = connection.Require("cids");
        if (raw.Length > 192)
            throw new NativeConnectionRefusedException("Provide up to three public Pinata IPFS block CIDs.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 3 || entries.Distinct(StringComparer.Ordinal).Count() != entries.Length)
            throw new NativeConnectionRefusedException("Choose one to three distinct IPFS block CIDs.");
        Array.Sort(entries, StringComparer.Ordinal);
        var blocks = entries.Select(ParseCid).ToArray();
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", entries))));
        return new Settings(blocks, scope);
    }

    private static Cid ParseCid(string value)
    {
        const string base58 = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";
        var isV0 = value.Length == 46 && value.StartsWith("Qm", StringComparison.Ordinal) && value.All(base58.Contains);
        var isV1 = value.Length == 59 &&
            (value.StartsWith("bafkrei", StringComparison.Ordinal) || value.StartsWith("bafybei", StringComparison.Ordinal)) &&
            value.All(character => character is >= 'a' and <= 'z' or >= '2' and <= '7');
        if (isV0 || isV1)
        {
            try
            {
                var cid = Cid.Decode(value);
                if (cid.Encode() == value)
                    return cid;
            }
            catch (Exception error) when (error is ArgumentException or FormatException or InvalidDataException or IOException)
            {
                throw new NativeConnectionRefusedException("Provide canonical SHA-256 IPFS block CIDs.");
            }
        }
        throw new NativeConnectionRefusedException("Provide canonical SHA-256 IPFS block CIDs.");
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Cid[] Blocks, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Blocks.Length)
                throw new ArgumentException("The Pinata block cursor does not belong to this source selection.");
            return offset;
        }
    }
}
