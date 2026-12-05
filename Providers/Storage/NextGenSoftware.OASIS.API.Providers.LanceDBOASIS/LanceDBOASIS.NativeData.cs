#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

public partial class LanceDBOASIS : INativeDataQueryProvider
{
    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.LanceDBOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var source = NativeSource(connection);
        return "lancedb-configured:" + source.NativeDirectory;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadEmbeddedAsync<IReadOnlyList<NativeDataSource>>(connection, async (source, token) =>
        {
            var sources = await source.ListApplicationTablesAsync(token);
            return sources.EnumerateArray().Select(name => new NativeDataSource(name.GetString()!, "table")).ToArray();
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadEmbeddedAsync(connection, async (source, token) =>
        {
            var response = await source.ReadApplicationPageAsync(sourceName, continuationToken!, pageSize, token);
            var records = response.GetProperty("records").EnumerateArray().Select(record =>
                new NativeRecord(sourceName, record.GetProperty("id").GetString()!,
                    record.GetProperty("fields").EnumerateObject().ToDictionary(field => field.Name,
                        field => NativeScalar(field.Value), StringComparer.Ordinal)!)).ToArray();
            return new NativeRecordPage(records, response.GetProperty("next").GetString());
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
            fields, limit, connection, cancellationToken);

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

    private LanceSdkKeyValueBackend NativeSource(NativeConnection? connection)
    {
        NativeConnectionGuard.RefuseUnsupported(connection, "LanceDB embedded");
        return Backend as LanceSdkKeyValueBackend ??
            throw new NativeConnectionRefusedException("Native table reads require a configured embedded LanceDB application database.");
    }

    private async Task<OASISResult<T>> ReadEmbeddedAsync<T>(NativeConnection? connection,
        Func<LanceSdkKeyValueBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            return new OASISResult<T>(await read(NativeSource(connection), cancellationToken)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The LanceDB SDK read timed out.");
        }
        catch (Exception cause) when (cause is InvalidOperationException or IOException or JsonException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The LanceDB application table could not be read.");
        }
    }

    private static object? NativeScalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        _ => value.GetRawText()
    };

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
