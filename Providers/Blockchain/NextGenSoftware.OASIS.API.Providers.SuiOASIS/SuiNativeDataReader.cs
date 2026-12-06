#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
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

namespace NextGenSoftware.OASIS.API.Providers.SuiOASIS;

/// <summary>Reads exact checkpointed transactions from the caller-selected Sui server.</summary>
public sealed class SuiNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "checkpointed-transactions";
    private const int MaximumDigests = 16;
    private static readonly Regex DigestPattern = new(@"\A[1-9A-HJ-NP-Za-km-z]{32,44}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.SuiOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        "Sui genesis " + Settings.Capture(connection).GenesisDigest;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await VerifyNetworkAsync(client, settings, token);
            return [new NativeDataSource(Source, "exact checkpointed Sui transactions")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the checkpointed transactions source and a page size from 1 to 1000.");

            var offset = 0;
            if (continuationToken != null)
            {
                offset = Array.BinarySearch(settings.Digests, continuationToken, StringComparer.Ordinal) + 1;
                if (offset <= 0)
                    throw new ArgumentException("Invalid Sui transaction cursor.");
            }

            await VerifyNetworkAsync(client, settings, token);
            var records = new List<NativeRecord>();
            while (offset < settings.Digests.Length && records.Count < Math.Min(pageSize, 4))
                records.Add(await ReadTransactionAsync(client, settings.Digests[offset++], token));

            return new NativeRecordPage(records, offset < settings.Digests.Length ? settings.Digests[offset - 1] : null);
        }, cancellationToken);

    private static async Task VerifyNetworkAsync(HttpClient client, Settings settings, CancellationToken token)
    {
        var data = await QueryAsync(client, "{ checkpoint(sequenceNumber: 0) { digest } }", null, token);
        if (data.GetProperty("checkpoint").GetProperty("digest").GetString() != settings.GenesisDigest)
            throw new NativeConnectionRefusedException("The endpoint reports a different Sui genesis checkpoint.");
    }

    private static async Task<NativeRecord> ReadTransactionAsync(HttpClient client, string digest, CancellationToken token)
    {
        const string query = """
            query ReadTransaction($digest: String!) {
              transaction(digest: $digest) {
                digest
                sender { address }
                effects { status timestamp checkpoint { sequenceNumber } }
              }
            }
            """;
        var data = await QueryAsync(client, query, new { digest }, token);
        var tx = data.GetProperty("transaction");
        var effects = tx.GetProperty("effects");
        if (tx.GetProperty("digest").GetString() != digest ||
            !effects.GetProperty("checkpoint").GetProperty("sequenceNumber").TryGetInt64(out var checkpoint) ||
            checkpoint < 0 || effects.GetProperty("status").ValueKind != JsonValueKind.String)
            throw new InvalidDataException("The Sui service did not return the requested checkpointed transaction.");

        var fields = tx.EnumerateObject()
            .ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal);
        fields["transactionDigest"] = digest;
        fields["checkpoint"] = checkpoint;
        fields["status"] = effects.GetProperty("status").GetString()!;
        return new NativeRecord(Source, digest, fields);
    }

    private static async Task<JsonElement> QueryAsync(HttpClient client, string query, object? variables,
        CancellationToken token)
    {
        object request = variables == null ? new { query } : new { query, variables };
        using var bodyContent = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(client.BaseAddress, bodyContent, token);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        if (body.RootElement.TryGetProperty("errors", out var errors) && errors.GetArrayLength() != 0)
            throw new InvalidDataException("The Sui GraphQL service returned errors.");
        return body.RootElement.GetProperty("data").Clone();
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Sui GraphQL transaction read timed out.");
        }
        catch (HttpRequestException cause) when (cause.StatusCode is { } status)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", $"The Sui GraphQL service returned HTTP {(int)status}.");
        }
        catch (InvalidDataException cause)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", cause.Message);
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Sui transaction could not be read as checkpointed.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string GenesisDigest, string[] Digests)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
                endpoint.Query.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Sui GraphQL RPC endpoint.");

            var input = connection.Require("transactionDigests");
            if (input.Length > MaximumDigests * 45)
                throw new ArgumentException("Select at most 16 checkpointed transaction digests.");
            var digests = input.Split(',', StringSplitOptions.TrimEntries);
            if (digests.Length > MaximumDigests || digests.Any(digest => !DigestPattern.IsMatch(digest)) ||
                digests.Distinct(StringComparer.Ordinal).Count() != digests.Length)
                throw new ArgumentException("Provide distinct comma-separated Sui transaction digests.");
            Array.Sort(digests, StringComparer.Ordinal);
            var genesis = connection.Require("genesisDigest");
            if (!DigestPattern.IsMatch(genesis))
                throw new ArgumentException("Provide the base58 Sui genesis checkpoint digest.");
            return new Settings(endpoint, genesis, digests);
        }
    }
}
