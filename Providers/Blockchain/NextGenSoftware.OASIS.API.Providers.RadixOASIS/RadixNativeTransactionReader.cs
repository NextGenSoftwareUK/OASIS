#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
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

namespace NextGenSoftware.OASIS.API.Providers.RadixOASIS;

/// <summary>Reads immutable Radix Gateway transactions by committed ledger state version.</summary>
public sealed class RadixNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "committed-transactions";
    private const int MaxPage = 100;
    public ProviderType NativeDataProviderType => ProviderType.RadixOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Network;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(Source, "committed Radix ledger state versions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the committed transaction source and a page size from 1 to 1000.");
            return ReadPageAsync(settings, client, continuationToken, pageSize, token);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)],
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

    private static async Task<NativeRecordPage> ReadPageAsync(Settings settings, HttpClient client,
        string? cursor, int requested, CancellationToken token)
    {
        var start = settings.ReadStart(cursor);
        var take = Math.Min(requested, MaxPage);
        var request = new
        {
            at_ledger_state = new { state_version = settings.To },
            from_ledger_state = new { state_version = start },
            kind_filter = "All",
            order = "Asc",
            limit_per_page = take
        };
        using var response = await client.PostAsJsonAsync("stream/transactions", request, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var result = document.RootElement;
        var ledger = result.GetProperty("ledger_state");
        if (ledger.GetProperty("network").GetString() != settings.Network ||
            ledger.GetProperty("state_version").GetInt64() != settings.To)
            throw new NativeConnectionRefusedException("The Radix Gateway returned a different network or ledger snapshot.");

        var rows = result.GetProperty("items");
        if (rows.GetArrayLength() == 0 || rows.GetArrayLength() > take)
            throw new InvalidDataException("The Radix Gateway returned an incomplete or oversized committed page.");

        var next = start;
        var records = new List<NativeRecord>();
        foreach (var row in rows.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var version = row.GetProperty("state_version").GetInt64();
            var status = row.GetProperty("transaction_status").GetString();
            if (version != next || version > settings.To || status is not ("CommittedSuccess" or "CommittedFailure"))
                throw new InvalidDataException("The Radix Gateway returned an unexpected or uncommitted ledger entry.");

            var fee = row.GetProperty("fee_paid").GetString() ?? throw new InvalidDataException();
            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["network"] = settings.Network, ["stateVersion"] = version, ["status"] = status,
                ["epoch"] = row.GetProperty("epoch").GetInt64(), ["round"] = row.GetProperty("round").GetInt64(),
                ["confirmedAt"] = row.GetProperty("confirmed_at").GetDateTimeOffset(),
                ["feePaidXrd"] = ExactDecimal(fee),
                ["intentHash"] = row.TryGetProperty("intent_hash", out var intent) ? intent.GetString()! : null!,
                ["transactionJson"] = row.GetRawText()
            };
            records.Add(new NativeRecord(Source, Number(version), fields));
            next++;
        }
        return new NativeRecordPage(records, next <= settings.To ? settings.Scope + ":" + Number(next) : null);
    }

    private static object ExactDecimal(string value)
    {
        if (value.Count(char.IsAsciiDigit) <= 28 &&
            decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
            return amount;
        return value;
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 16 * 1024 * 1024
            };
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Radix Gateway read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The committed Radix transaction range could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Radix Gateway endpoint, network and state version bounds.");
        connection.RequireOnly("endpoint", "network", "fromStateVersion", "toStateVersion");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Radix Gateway endpoint.");
        var network = connection.Require("network");
        if (network.Length is < 1 or > 32 || network.Any(ch => ch is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
            throw new ArgumentException("Supply the Radix network name exposed by the Gateway.");
        var from = ParseNumber(connection.Require("fromStateVersion"));
        var to = ParseNumber(connection.Require("toStateVersion"));
        if (from < 1 || to < from || to == long.MaxValue || to - from >= 1000)
            throw new ArgumentException("Supply a positive range of at most 1,000 committed state versions.");

        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(network + "|" + Number(from) + "|" + Number(to))));
        return new Settings(new Uri(endpoint.AbsoluteUri.TrimEnd('/') + "/"), network, from, to, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static long ParseNumber(string value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number :
            throw new InvalidDataException("Expected a nonnegative Radix ledger version.");

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Network, long From, long To, string Scope)
    {
        internal long ReadStart(string? cursor)
        {
            if (cursor == null)
                return From;
            if (cursor.Length is < 66 or > 84 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal))
                throw new ArgumentException("The cursor does not belong to this Radix ledger range.");
            var next = ParseNumber(cursor[65..]);
            if (next <= From || next > To)
                throw new ArgumentException("The cursor is outside this Radix ledger range.");
            return next;
        }
    }
}
