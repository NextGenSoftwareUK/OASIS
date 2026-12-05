#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.NEAROASIS;

/// <summary>Reads exact finalized transactions from the caller-selected NEAR server.</summary>
public sealed class NearNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "finalized-transactions";
    private const int MaximumHashes = 16;
    private static readonly Regex HashPattern = new(@"\A[1-9A-HJ-NP-Za-km-z]{32,44}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.NEAROASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).ChainId;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await VerifyNetworkAsync(settings, client, token);
            return [new NativeDataSource(Source, "exact finalized NEAR transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the finalized transactions source and a page size from 1 to 1000.");

            var offset = 0;
            if (continuationToken != null)
            {
                offset = Array.BinarySearch(settings.Hashes, continuationToken, StringComparer.Ordinal) + 1;
                if (offset <= 0)
                    throw new ArgumentException("Invalid NEAR transaction cursor.");
            }

            await VerifyNetworkAsync(settings, client, token);
            var records = new List<NativeRecord>();
            while (offset < settings.Hashes.Length && records.Count < Math.Min(pageSize, 4))
                records.Add(await ReadTransactionAsync(settings, client, settings.Hashes[offset++], token));

            return new NativeRecordPage(records, offset < settings.Hashes.Length ? settings.Hashes[offset - 1] : null);
        }, cancellationToken);

    private static async Task VerifyNetworkAsync(Settings settings, HttpClient client, CancellationToken token)
    {
        var status = await RpcAsync(client, "status", Array.Empty<object>(), token);
        if (status.GetProperty("chain_id").GetString() != settings.ChainId)
            throw new NativeConnectionRefusedException("The RPC server reported a different NEAR chain.");
    }

    private static async Task<NativeRecord> ReadTransactionAsync(Settings settings, HttpClient client, string hash, CancellationToken token)
    {
        var result = await RpcAsync(client, "tx", new
        {
            tx_hash = hash,
            sender_account_id = settings.Signer,
            wait_until = "FINAL"
        }, token);
        var transaction = result.GetProperty("transaction");
        if (result.GetProperty("final_execution_status").GetString() != "FINAL" ||
            transaction.GetProperty("hash").GetString() != hash ||
            transaction.GetProperty("signer_id").GetString() != settings.Signer)
            throw new InvalidDataException("The RPC server did not return the requested finalized transaction.");

        var fields = transaction.EnumerateObject().ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
        fields["transactionHash"] = hash;
        fields["receiverId"] = transaction.GetProperty("receiver_id").GetString()!;
        fields["signerId"] = settings.Signer;
        fields["executionStatusJson"] = result.GetProperty("status").GetRawText();
        fields["executionOutcomeJson"] = result.GetProperty("transaction_outcome").GetRawText();
        return new NativeRecord(Source, hash, fields);
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object parameters, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("", new { jsonrpc = "2.0", id = "native-import", method, @params = parameters }, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var envelope = body.RootElement;
        if (envelope.GetProperty("id").GetString() != "native-import" ||
            envelope.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("The NEAR node rejected the transaction request.");
        return envelope.GetProperty("result").Clone();
    }

    private static object ToField(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDouble(out var real) && double.IsFinite(real) => real,
        JsonValueKind.Null => null!,
        _ => value.Clone()
    };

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

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The NEAR transaction read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The NEAR transaction could not be read as finalized.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string ChainId, string Signer, string[] Hashes)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS NEAR JSON-RPC endpoint.");

            var input = connection.Require("transactionHashes");
            if (input.Length > MaximumHashes * 45)
                throw new ArgumentException("Select at most 16 finalized transaction hashes.");
            var hashes = input.Split(',');
            if (hashes.Length > MaximumHashes || hashes.Any(hash => !HashPattern.IsMatch(hash)) ||
                hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
                throw new ArgumentException("Provide distinct comma-separated NEAR transaction hashes.");
            Array.Sort(hashes, StringComparer.Ordinal);
            var signer = connection.Require("signerId");
            var chain = connection.Require("chainId");
            if (signer.Length is < 2 or > 64 || signer.Any(character => character is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_')) ||
                chain.Length > 128 || chain.Any(char.IsControl))
                throw new ArgumentException("Provide the transaction signer account and NEAR chain ID.");
            return new Settings(endpoint, chain, signer, hashes);
        }
    }
}
