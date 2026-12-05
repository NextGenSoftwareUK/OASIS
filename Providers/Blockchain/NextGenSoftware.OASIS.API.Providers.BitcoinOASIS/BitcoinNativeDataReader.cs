#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.BitcoinOASIS;

/// <summary>Imports and virtually maps exact confirmed transactions through an indexed Bitcoin Core node.</summary>
public sealed class BitcoinNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "confirmed-transactions";
    private const int MaximumTransactions = 16;
    private static readonly Regex HashPattern = new(@"\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant);
    private const long MaxMoney = 21_000_000L * 100_000_000L;

    public ProviderType NativeDataProviderType => ProviderType.BitcoinOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => "bitcoin:" + Settings.Capture(connection).Network;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await VerifyNetworkAsync(settings, client, token);
            return [new NativeDataSource(Source, "exact confirmed Bitcoin transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the confirmed transactions source and a page size from 1 to 1000.");
            var index = 0;
            if (continuationToken != null)
            {
                index = Array.BinarySearch(settings.Transactions, continuationToken, StringComparer.Ordinal) + 1;
                if (index <= 0)
                    throw new ArgumentException("Invalid Bitcoin transaction continuation.");
            }

            await VerifyNetworkAsync(settings, client, token);
            var records = new List<NativeRecord>();
            while (index < settings.Transactions.Length && records.Count < Math.Min(pageSize, 4))
            {
                var transaction = settings.Transactions[index++];
                var result = await RpcAsync(client, "getrawtransaction", new object[] { transaction, 1 }, token);
                records.Add(ParseTransaction(result, transaction));
            }

            return new NativeRecordPage(records, index < settings.Transactions.Length ? settings.Transactions[index - 1] : null);
        }, cancellationToken);

    private static NativeRecord ParseTransaction(JsonElement transaction, string expected)
    {
        if (!string.Equals(transaction.GetProperty("txid").GetString(), expected, StringComparison.OrdinalIgnoreCase) ||
            !transaction.TryGetProperty("confirmations", out var confirmations) || confirmations.GetInt64() < 1 ||
            !transaction.TryGetProperty("blockhash", out var blockHash) || blockHash.GetString() is not { } hash ||
            !HashPattern.IsMatch(hash))
            throw new InvalidDataException("The indexed node returned a different or unconfirmed Bitcoin transaction.");

        var inputs = transaction.GetProperty("vin");
        var outputs = transaction.GetProperty("vout");
        long outputSatoshis = 0;
        foreach (var output in outputs.EnumerateArray())
        {
            var amount = output.GetProperty("value").GetDecimal();
            if (amount < 0 || amount > 21_000_000m)
                throw new InvalidDataException("The transaction contains an invalid Bitcoin output amount.");
            var satoshis = amount * 100_000_000m;
            if (satoshis != decimal.Truncate(satoshis))
                throw new InvalidDataException("The transaction contains an invalid Bitcoin output amount.");
            outputSatoshis += (long)satoshis;
            if (outputSatoshis > MaxMoney)
                throw new InvalidDataException("The transaction total exceeds the Bitcoin monetary limit.");
        }

        return new NativeRecord(Source, expected, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["transactionId"] = expected,
            ["blockHash"] = hash.ToLowerInvariant(),
            ["blockTimeUnixSeconds"] = transaction.GetProperty("blocktime").GetInt64(),
            ["confirmations"] = confirmations.GetInt64(),
            ["size"] = transaction.GetProperty("size").GetInt64(),
            ["virtualSize"] = transaction.GetProperty("vsize").GetInt64(),
            ["weight"] = transaction.GetProperty("weight").GetInt64(),
            ["lockTime"] = transaction.GetProperty("locktime").GetInt64(),
            ["inputCount"] = (long)inputs.GetArrayLength(),
            ["outputCount"] = (long)outputs.GetArrayLength(),
            ["outputSatoshis"] = outputSatoshis,
            ["inputsJson"] = inputs.GetRawText(),
            ["outputsJson"] = outputs.GetRawText()
        });
    }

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

    private static async Task VerifyNetworkAsync(Settings settings, HttpClient client, CancellationToken token)
    {
        var chain = await RpcAsync(client, "getblockchaininfo", Array.Empty<object>(), token);
        if (chain.GetProperty("chain").GetString() != settings.Network)
            throw new NativeConnectionRefusedException("The Bitcoin node reports a different network from the one selected.");
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] parameters, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("", new { jsonrpc = "2.0", id = "track4", method, @params = parameters }, token);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = json.RootElement;
        if (root.GetProperty("id").GetString() != "track4" ||
            (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null))
            throw new InvalidDataException("The indexed Bitcoin node rejected the transaction request.");
        return root.GetProperty("result").Clone();
    }

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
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
            if (settings.Username != null)
            {
                var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(settings.Username + ":" + settings.Password));
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);
            }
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Bitcoin transaction read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The transaction could not be read as confirmed on the selected indexed Bitcoin node.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Network, string[] Transactions, string? Username, string? Password)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Bitcoin Core RPC endpoint.");

            var network = connection.Require("network");
            if (network is not ("main" or "test" or "testnet4" or "signet" or "regtest"))
                throw new ArgumentException("Select a Bitcoin Core network.");
            var username = connection.Optional("username");
            var password = connection.Optional("password");
            if ((username == null) != (password == null) || username?.Contains(':') == true)
                throw new ArgumentException("Provide both RPC username and password, or use an authenticated endpoint.");
            var input = connection.Require("txids");
            if (input.Length > MaximumTransactions * 65)
                throw new ArgumentException("Select at most 16 confirmed transaction IDs.");
            var transactions = input.Split(',').Select(id => id.ToLowerInvariant()).ToArray();
            if (transactions.Length > MaximumTransactions || transactions.Any(id => !HashPattern.IsMatch(id)) ||
                transactions.Distinct(StringComparer.Ordinal).Count() != transactions.Length)
                throw new ArgumentException("Provide distinct comma-separated Bitcoin transaction IDs.");
            Array.Sort(transactions, StringComparer.Ordinal);
            return new Settings(endpoint, network, transactions, username, password);
        }
    }
}
