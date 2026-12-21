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

namespace NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS;

/// <summary>Reads surviving public subscription metadata from the retired Chainlink Functions Router.</summary>
public sealed class ChainlinkFunctionsNativeSubscriptionReader : INativeDataQueryProvider
{
    internal const string Source = "chainlink-functions/ethereum-subscriptions";
    public ProviderType NativeDataProviderType => ProviderType.ChainlinkFunctionsOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return FunctionsRouterReadClient.Endpoint;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await reader.VerifyChainAsync(token);
            await reader.ReadAsync(settings.SubscriptionIds[0], token);
            return [new NativeDataSource(Source, "public Chainlink Functions subscription summaries")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Chainlink Functions subscription source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.SubscriptionIds.Length, start + pageSize);
            await reader.VerifyChainAsync(token);
            var observations = await Task.WhenAll(settings.SubscriptionIds[start..end].Select(id => reader.ReadAsync(id, token)));
            var records = observations.OfType<FunctionsRouterReadClient.Observation>().Select(row =>
                new NativeRecord(Source, row.Id, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["name"] = "Chainlink Functions subscription " + row.Id,
                    ["ChainlinkFunctionsSubscriptionId"] = row.Id,
                    ["ChainlinkFunctionsRouter"] = ChainlinkFunctionsOASIS.MainnetRouter,
                    ["ChainlinkFunctionsFinalizedBlock"] = row.FinalizedBlockHash,
                    ["ChainlinkFunctionsConsumerCount"] = row.ConsumerCount
                })).ToArray();
            var next = end < settings.SubscriptionIds.Length ? settings.Scope + ":" + Number(end) : null;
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
        Func<Settings, FunctionsRouterReadClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var reader = new FunctionsRouterReadClient();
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Chainlink Functions subscription read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or IOException or FormatException or OverflowException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Chainlink Functions subscription could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide exact positive Chainlink Functions subscription IDs.");
        connection.RequireOnly("subscriptionIds");
        var raw = connection.Require("subscriptionIds");
        if (raw.Length > 184)
            throw new NativeConnectionRefusedException("Provide up to eight positive subscription IDs.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Provide up to eight positive subscription IDs.");
        var ids = new ulong[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (!ulong.TryParse(entries[index], NumberStyles.None, CultureInfo.InvariantCulture, out ids[index]) || ids[index] == 0)
                throw new NativeConnectionRefusedException("Subscription IDs must be positive decimal integers.");
        }
        if (ids.Distinct().Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose distinct subscription IDs.");
        Array.Sort(ids);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture))))));
        return new Settings(ids, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(ulong[] SubscriptionIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= SubscriptionIds.Length)
                throw new ArgumentException("The Chainlink Functions cursor does not belong to this source selection.");
            return offset;
        }
    }
}
