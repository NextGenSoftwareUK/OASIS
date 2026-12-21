#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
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

namespace NextGenSoftware.OASIS.API.Providers.TRONOASIS;

/// <summary>Reads exact solidified transactions from the caller-selected TRON server.</summary>
public sealed class TronNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "solidified-transactions";
    private const int MaximumHashes = 16;
    private static readonly Regex HashPattern = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.TRONOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        "TRON genesis " + Settings.Capture(connection).GenesisBlockId;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await VerifyNetworkAsync(client, settings, token);
            return [new NativeDataSource(Source, "exact solidified TRON user transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the solidified transactions source and a page size from 1 to 1000.");

            var offset = 0;
            if (continuationToken != null)
            {
                offset = Array.BinarySearch(settings.Hashes, continuationToken, StringComparer.Ordinal) + 1;
                if (offset <= 0)
                    throw new ArgumentException("Invalid TRON transaction cursor.");
            }

            await VerifyNetworkAsync(client, settings, token);
            var records = new List<NativeRecord>();
            while (offset < settings.Hashes.Length && records.Count < Math.Min(pageSize, 4))
                records.Add(await ReadTransactionAsync(client, settings.Hashes[offset++], token));

            return new NativeRecordPage(records, offset < settings.Hashes.Length ? settings.Hashes[offset - 1] : null);
        }, cancellationToken);

    private static async Task VerifyNetworkAsync(HttpClient client, Settings settings, CancellationToken token)
    {
        var block = await GetAsync(client, "getblockbynum", new { num = 0 }, token);
        if (!string.Equals(block.GetProperty("blockID").GetString(), settings.GenesisBlockId, StringComparison.OrdinalIgnoreCase))
            throw new NativeConnectionRefusedException("The SolidityNode reports a different TRON genesis block.");
    }

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, string hash, CancellationToken token)
    {
        var query = new { value = hash };
        var tx = await GetAsync(client, "gettransactionbyid", query, token);
        var rawHex = tx.GetProperty("raw_data_hex").GetString();
        if (!string.Equals(tx.GetProperty("txID").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(rawHex) || rawHex.Length > 512 * 1024 ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(Convert.FromHexString(rawHex))), hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The SolidityNode did not return the requested signed transaction body.");

        var receipt = await GetAsync(client, "gettransactioninfobyid", query, token);
        if (!string.Equals(receipt.GetProperty("id").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            !receipt.GetProperty("blockNumber").TryGetInt64(out var blockNumber) || blockNumber <= 0)
            throw new InvalidDataException("The SolidityNode did not return the requested transaction receipt.");

        var fields = tx.EnumerateObject()
            .ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
        fields["transactionHash"] = hash;
        fields["blockNumber"] = blockNumber;
        fields["transactionInfo"] = receipt;
        return new NativeRecord(Source, hash, fields);
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string operation, object request,
        CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("walletsolidity/" + operation, request, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        return document.RootElement.Clone();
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
            if (settings.Token != null)
                client.DefaultRequestHeaders.Add("TRON-PRO-API-KEY", settings.Token);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The TRON transaction read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The TRON transaction could not be read as solidified.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string GenesisBlockId, string[] Hashes, string? Token)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
                endpoint.Query.Length != 0 || endpoint.AbsolutePath != "/" ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS TRON SolidityNode HTTP API origin.");

            var input = connection.Require("transactionHashes");
            if (input.Length > MaximumHashes * 66)
                throw new ArgumentException("Select at most 16 solidified transaction hashes.");
            var hashes = input.Split(',', StringSplitOptions.TrimEntries).Select(hash => hash.ToLowerInvariant()).ToArray();
            if (hashes.Length > MaximumHashes || hashes.Any(hash => !HashPattern.IsMatch(hash)) ||
                hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
                throw new ArgumentException("Provide distinct comma-separated TRON transaction hashes.");
            Array.Sort(hashes, StringComparer.Ordinal);
            var genesis = connection.Require("genesisBlockId").ToLowerInvariant();
            if (!HashPattern.IsMatch(genesis))
                throw new ArgumentException("Provide the 64-digit hexadecimal TRON genesis block ID.");
            var token = connection.Optional("apiKey");
            if (token != null && (endpoint.Scheme != "https" || token.Length > 4096 || token.Any(char.IsControl)))
                throw new NativeConnectionRefusedException("TRON API keys require an HTTPS endpoint.");
            return new Settings(endpoint, genesis, hashes, token);
        }
    }
}
