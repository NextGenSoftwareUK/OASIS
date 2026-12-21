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

namespace NextGenSoftware.OASIS.API.Providers.EclipseOASIS;

/// <summary>Reads exact finalized Eclipse ledger transactions from the caller's RPC endpoint.</summary>
public sealed class EclipseNativeTransactionReader : INativeDataQueryProvider
{
    private const string Source = "finalized-transactions";
    private const int MaxHashes = 16;
    public ProviderType NativeDataProviderType => ProviderType.EclipseOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Genesis;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, (_, _, _) =>
            Task.FromResult<IReadOnlyList<NativeDataSource>>([new NativeDataSource(Source, "finalized Eclipse transactions")]),
            cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the finalized transactions source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Hashes.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadEclipseAsync(client, settings.Hashes[index], token));
            var next = end < settings.Hashes.Length ? settings.Scope + ":" + Number(end) : null;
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

    private static async Task<NativeRecord> ReadEclipseAsync(HttpClient client, string signature, CancellationToken token)
    {
        var result = await RpcAsync(client, "getTransaction", [signature,
            new { commitment = "finalized", encoding = "jsonParsed", maxSupportedTransactionVersion = 0 }], token);
        var transaction = result.GetProperty("transaction");
        var signatures = transaction.GetProperty("signatures");
        if (signatures.GetArrayLength() == 0 || signatures[0].GetString() != signature)
            throw new InvalidDataException("The finalized Eclipse result does not match the requested signature.");
        var message = transaction.GetProperty("message");
        var meta = result.GetProperty("meta");
        var slot = result.GetProperty("slot").GetInt64();
        if (slot < 1)
            throw new InvalidDataException("The Eclipse node returned an invalid finalized slot.");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["signature"] = signature, ["slot"] = slot, ["feeAtomic"] = meta.GetProperty("fee").GetInt64(),
            ["succeeded"] = meta.GetProperty("err").ValueKind == JsonValueKind.Null,
            ["accountCount"] = (long)message.GetProperty("accountKeys").GetArrayLength(),
            ["instructionCount"] = (long)message.GetProperty("instructions").GetArrayLength(),
            ["transactionJson"] = result.GetRawText()
        };
        if (result.TryGetProperty("blockTime", out var timestamp) && timestamp.ValueKind == JsonValueKind.Number)
            fields["timestampUnixSeconds"] = timestamp.GetInt64();
        return new NativeRecord(Source, signature, fields);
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
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            var genesis = await RpcAsync(client, "getGenesisHash", [], token);
            if (genesis.GetString() != settings.Genesis)
                throw new NativeConnectionRefusedException("The Eclipse node reported a different SVM genesis hash.");
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Eclipse transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested finalized Eclipse transaction could not be read.");
        }
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] parameters, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("", new { jsonrpc = "2.0", id = 1, method, @params = parameters }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (document.RootElement.GetProperty("id").GetInt32() != 1 ||
            document.RootElement.TryGetProperty("error", out _) ||
            !document.RootElement.TryGetProperty("result", out var result))
            throw new InvalidDataException("The Eclipse node did not complete the read request.");
        return result.Clone();
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide the Eclipse RPC endpoint, genesis hash and transaction signatures.");
        connection.RequireOnly("rpcUrl", "genesisHash", "signatures");
        if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.Query.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Eclipse RPC endpoint endpoint.");

        var genesisHash = connection.Require("genesisHash");
        if (genesisHash.Length is < 32 or > 44 || !IsBase58(genesisHash))
            throw new ArgumentException("Supply the Eclipse SVM genesis hash.");
        var input = connection.Require("signatures");
        if (input.Length > MaxHashes * 90)
            throw new ArgumentException("Supply up to 16 Eclipse transaction signatures.");
        var hashes = input.Split(',', StringSplitOptions.TrimEntries).ToArray();
        if (hashes.Length > MaxHashes || hashes.Any(h => h.Length is < 64 or > 88 || !IsBase58(h)) || hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
            throw new ArgumentException("Supply distinct comma-separated Eclipse transaction signatures.");
        Array.Sort(hashes, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(genesisHash + "|" + string.Join(",", hashes))));
        return new Settings(endpoint, genesisHash, hashes, scope);
    }

    private static bool IsBase58(string value) => value.All(ch =>
        "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz".Contains(ch));

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Genesis, string[] Hashes, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Hashes.Length)
                throw new ArgumentException("The Eclipse cursor does not belong to this transaction selection.");
            return offset;
        }
    }
}
