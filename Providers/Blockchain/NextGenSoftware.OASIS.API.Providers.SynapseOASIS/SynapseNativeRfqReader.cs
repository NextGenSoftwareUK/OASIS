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

namespace NextGenSoftware.OASIS.API.Providers.SynapseOASIS;

/// <summary>Reads exact native RFQ bridge records from the Synapse Indexer API.</summary>
public sealed class SynapseNativeRfqReader : INativeDataQueryProvider
{
    private const string Source = "rfq-transactions";
    private const int MaxTransactions = 16;
    private static readonly Uri Endpoint = new("https://api.synapseprotocol.com/");
    public ProviderType NativeDataProviderType => ProviderType.SynapseOASIS;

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
            await ReadTransactionAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "native Synapse RFQ bridge transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the RFQ transactions source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadTransactionAsync(client, settings.Ids[index], token));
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

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, string id, CancellationToken token)
    {
        using var response = await client.GetAsync(new Uri(Endpoint, "transaction-id/" + id), token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var row = document.RootElement;
        var bridge = row.GetProperty("Bridge");
        if (!string.Equals(bridge.GetProperty("transactionId").GetString(), id, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The Synapse indexer returned a different RFQ transaction ID.");
        var request = row.GetProperty("BridgeRequest");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionId"] = id,
            ["originChainId"] = bridge.GetProperty("originChainId").GetInt64(),
            ["destinationChainId"] = bridge.GetProperty("destChainId").GetInt64(),
            ["originToken"] = bridge.GetProperty("originToken").GetString()!,
            ["destinationToken"] = bridge.GetProperty("destToken").GetString()!,
            ["originAmount"] = Amount(bridge, "originAmountFormatted"),
            ["destinationAmount"] = Amount(bridge, "destAmountFormatted"),
            ["originTransaction"] = request.GetProperty("transactionHash").GetString()!,
            ["originTimestampUnixSeconds"] = request.GetProperty("blockTimestamp").GetInt64(),
            ["relayTransaction"] = ReadEvent(row, "BridgeRelay")!,
            ["claimTransaction"] = ReadEvent(row, "BridgeClaim")!,
            ["refundTransaction"] = ReadEvent(row, "BridgeRefund")!,
            ["transactionJson"] = row.GetRawText()
        };
        return new NativeRecord(Source, id, fields);
    }

    private static string? ReadEvent(JsonElement row, string name) =>
        row.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Object &&
        item.TryGetProperty("transactionHash", out var hash) ? hash.GetString() : null;

    private static string Amount(JsonElement row, string name)
    {
        var amount = row.GetProperty(name).GetString();
        if (amount == null || amount.Length is < 1 or > 100)
            throw new InvalidDataException("The Synapse indexer omitted a decimal amount.");
        var parts = amount.Split('.');
        if (parts.Length > 2 || parts.Any(part => part.Length == 0 || !part.All(char.IsAsciiDigit)))
            throw new InvalidDataException("The Synapse indexer returned an invalid decimal amount.");
        return amount;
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Synapse RFQ transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Synapse RFQ transaction could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide Synapse RFQ transaction IDs.");
        connection.RequireOnly("transactionIds");
        var input = connection.Require("transactionIds");
        if (input.Length > MaxTransactions * 67)
            throw new ArgumentException("Supply up to 16 Synapse RFQ transaction IDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxTransactions || ids.Any(id => !IsHex(id, 32)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte Synapse RFQ transaction IDs.");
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
                throw new ArgumentException("The Synapse cursor does not belong to this RFQ transaction selection.");
            return offset;
        }
    }
}
