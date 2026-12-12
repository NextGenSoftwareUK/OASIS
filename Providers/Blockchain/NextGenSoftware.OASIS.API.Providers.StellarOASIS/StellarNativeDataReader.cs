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

namespace NextGenSoftware.OASIS.API.Providers.StellarOASIS;

/// <summary>Reads exact validated transactions from the caller-selected Stellar Horizon server.</summary>
public sealed class StellarNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "ledger-transactions";
    private const int MaximumHashes = 16;
    private static readonly Regex HashPattern = new(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.StellarOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).NetworkPassphrase;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await VerifyNetworkAsync(client, settings, token);
            return [new NativeDataSource(Source, "exact validated Stellar Horizon transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the validated transactions source and a page size from 1 to 1000.");

            var offset = 0;
            if (continuationToken != null)
            {
                offset = Array.BinarySearch(settings.Hashes, continuationToken, StringComparer.Ordinal) + 1;
                if (offset <= 0)
                    throw new ArgumentException("Invalid Stellar Horizon transaction cursor.");
            }

            await VerifyNetworkAsync(client, settings, token);
            var records = new List<NativeRecord>();
            while (offset < settings.Hashes.Length && records.Count < Math.Min(pageSize, 4))
                records.Add(await ReadTransactionAsync(client, settings.Hashes[offset++], token));

            return new NativeRecordPage(records, offset < settings.Hashes.Length ? settings.Hashes[offset - 1] : null);
        }, cancellationToken);

    private static async Task VerifyNetworkAsync(HttpClient client, Settings settings, CancellationToken token)
    {
        using var response = await client.GetAsync("", token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (document.RootElement.GetProperty("network_passphrase").GetString() != settings.NetworkPassphrase)
            throw new NativeConnectionRefusedException("Horizon reports a different Stellar network passphrase.");
    }

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, string hash, CancellationToken token)
    {
        using var response = await client.GetAsync("transactions/" + hash, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var tx = body.RootElement;
        if (!string.Equals(tx.GetProperty("hash").GetString(), hash, StringComparison.OrdinalIgnoreCase) ||
            tx.GetProperty("ledger").GetInt64() <= 0 ||
            tx.GetProperty("successful").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Horizon did not return the requested ledger transaction.");

        var fields = tx.EnumerateObject().Where(field => field.Name != "_links")
            .ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
        fields["transactionHash"] = hash;
        return new NativeRecord(Source, hash, fields);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Stellar Horizon transaction read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Stellar Horizon transaction could not be read as validated.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string NetworkPassphrase, string[] Hashes)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
                endpoint.Query.Length != 0 || endpoint.AbsolutePath != "/" ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Stellar Horizon endpoint.");

            var input = connection.Require("transactionHashes");
            if (input.Length > MaximumHashes * 65)
                throw new ArgumentException("Select at most 16 validated transaction hashes.");
            var hashes = input.Split(',').Select(hash => hash.ToLowerInvariant()).ToArray();
            if (hashes.Length > MaximumHashes || hashes.Any(hash => !HashPattern.IsMatch(hash)) ||
                hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
                throw new ArgumentException("Provide distinct comma-separated Stellar Horizon transaction hashes.");
            Array.Sort(hashes, StringComparer.Ordinal);
            var passphrase = connection.Require("networkPassphrase");
            if (passphrase.Length > 512 || passphrase.Any(char.IsControl))
                throw new ArgumentException("Provide the Stellar network passphrase reported by Horizon.");
            return new Settings(endpoint, passphrase, hashes);
        }
    }
}
