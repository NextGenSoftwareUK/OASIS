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

namespace NextGenSoftware.OASIS.API.Providers.AlgorandOASIS;

/// <summary>Reads confirmed Algorand Indexer transactions in a fixed round range.</summary>
public sealed class AlgorandNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "confirmed-transactions";
    private const int MaxPage = 100;
    public ProviderType NativeDataProviderType => ProviderType.AlgorandOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return settings.GenesisId + ":" + settings.GenesisHash;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadPageAsync(settings, client, null, 1, token);
            return [new NativeDataSource(Source, "confirmed Algorand rounds")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the confirmed transaction source and a page size from 1 to 1000.");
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
        var after = settings.ReadAfter(cursor);
        var header = await GetAsync(client, "blocks/" + Number(settings.To) + "?header-only=true", token);
        if (header.GetProperty("genesis-id").GetString() != settings.GenesisId ||
            header.GetProperty("genesis-hash").GetString() != settings.GenesisHash)
            throw new NativeConnectionRefusedException("The Indexer block genesis does not match the supplied Algorand network.");

        var take = Math.Min(requested, MaxPage);
        var path = "transactions?min-round=" + Number(settings.From) +
            "&max-round=" + Number(settings.To) + "&limit=" + Number(take);
        if (after != null)
            path += "&next=" + Uri.EscapeDataString(after);
        var page = await GetAsync(client, path, token);
        if (page.GetProperty("current-round").GetInt64() < settings.To)
            throw new InvalidDataException("The Indexer has not reached the selected transaction range.");

        var transactions = page.GetProperty("transactions");
        if (transactions.GetArrayLength() > take)
            throw new InvalidDataException("The Indexer exceeded the requested page size.");
        var records = new List<NativeRecord>();
        var identifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tx in transactions.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var round = tx.GetProperty("confirmed-round").GetInt64();
            var id = tx.GetProperty("id").GetString();
            if (round < settings.From || round > settings.To || id is not { Length: 52 } ||
                id.Any(ch => ch is not (>= 'A' and <= 'Z' or >= '2' and <= '7')) || !identifiers.Add(id))
                throw new InvalidDataException("The Indexer returned a duplicate, malformed or out-of-range transaction.");

            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["transactionId"] = id, ["confirmedRound"] = round,
                ["roundOffset"] = tx.GetProperty("intra-round-offset").GetInt64(),
                ["timestampUnixSeconds"] = tx.GetProperty("round-time").GetInt64(),
                ["transactionType"] = tx.GetProperty("tx-type").GetString()!,
                ["sender"] = tx.GetProperty("sender").GetString()!,
                ["feeMicroAlgos"] = tx.GetProperty("fee").GetDecimal(),
                ["transactionJson"] = tx.GetRawText()
            };
            if (tx.TryGetProperty("payment-transaction", out var payment))
            {
                fields["receiver"] = payment.GetProperty("receiver").GetString()!;
                fields["paymentMicroAlgos"] = payment.GetProperty("amount").GetDecimal();
            }
            if (tx.TryGetProperty("asset-transfer-transaction", out var asset))
            {
                fields["receiver"] = asset.GetProperty("receiver").GetString()!;
                fields["assetId"] = asset.GetProperty("asset-id").GetDecimal();
                fields["assetAmount"] = asset.GetProperty("amount").GetDecimal();
            }
            records.Add(new NativeRecord(Source, id, fields));
        }

        var next = records.Count > 0 && page.TryGetProperty("next-token", out var native) ? native.GetString() : null;
        if (next != null && (next.Length is < 1 or > 1024 || next == after))
            throw new InvalidDataException("The Indexer paging token did not advance.");
        return new NativeRecordPage(records, next == null ? null : settings.Scope + ":" + next);
    }

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            if (settings.ApiToken != null)
                client.DefaultRequestHeaders.Add("X-Indexer-API-Token", settings.ApiToken);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Algorand Indexer read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException or
            HttpRequestException or JsonException or InvalidDataException or IOException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Algorand transaction range could not be read.");
        }
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path, CancellationToken token)
    {
        using var response = await client.GetAsync(path, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return document.RootElement.Clone();
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the Algorand Indexer endpoint, genesis, and round range.");
        connection.RequireOnly("endpoint", "genesisId", "genesisHash", "fromRound", "toRound", "apiToken");
        if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Algorand Indexer endpoint.");

        var id = connection.Require("genesisId");
        var genesis = connection.Require("genesisHash");
        if (id.Length is < 1 or > 64 || id.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '-')) ||
            genesis.Length != 44 || Convert.FromBase64String(genesis).Length != 32)
            throw new ArgumentException("Provide a valid Algorand genesis ID and 32-byte Base64 hash.");
        var from = ParseNumber(connection.Require("fromRound"));
        var to = ParseNumber(connection.Require("toRound"));
        if (from < 1 || to < from || to - from >= 32)
            throw new ArgumentException("Supply up to 32 positive confirmed rounds.");
        var root = endpoint.AbsoluteUri.TrimEnd('/');
        if (!endpoint.AbsolutePath.TrimEnd('/').EndsWith("/v2", StringComparison.Ordinal))
            root += "/v2";
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id + "|" + genesis + "|" + Number(from) + "|" + Number(to))));
        return new Settings(new Uri(root + "/"), id, genesis, from, to, connection.Optional("apiToken"), scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static long ParseNumber(string value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed :
            throw new InvalidDataException("Expected a nonnegative Algorand round.");

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string GenesisId, string GenesisHash, long From, long To,
        string? ApiToken, string Scope)
    {
        internal string? ReadAfter(string? cursor)
        {
            if (cursor == null)
                return null;
            if (cursor.Length is < 66 or > 1089 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal))
                throw new ArgumentException("The cursor does not belong to this Algorand round range.");
            return cursor[65..];
        }
    }
}
