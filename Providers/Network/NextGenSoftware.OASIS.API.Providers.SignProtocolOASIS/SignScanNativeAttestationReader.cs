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

namespace NextGenSoftware.OASIS.API.Providers.SignProtocolOASIS;

/// <summary>Reads exact onchain EVM attestations from the official SignScan mainnet index.</summary>
public sealed class SignScanNativeAttestationReader : INativeDataQueryProvider
{
    private const string Source = "onchain-attestations";
    private const int MaxAttestations = 16;
    private static readonly Uri Endpoint = new("https://mainnet-rpc.sign.global/api/");
    public ProviderType NativeDataProviderType => ProviderType.SignProtocolOASIS;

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
            await ReadAttestationAsync(client, settings.Ids[0], token);
            return [new NativeDataSource(Source, "Sign Protocol onchain EVM attestations")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the attestations source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadAttestationAsync(client, settings.Ids[index], token));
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

    private static async Task<NativeRecord> ReadAttestationAsync(HttpClient client, string id, CancellationToken token)
    {
        using var response = await client.GetAsync(new Uri(Endpoint,
            "index/attestations?mode=onchain&page=1&size=2&id=" + Uri.EscapeDataString(id)), token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var envelope = document.RootElement;
        var data = envelope.GetProperty("data");
        var rows = data.GetProperty("rows");
        if (!envelope.GetProperty("success").GetBoolean() || data.GetProperty("total").GetInt64() != 1 ||
            rows.GetArrayLength() != 1)
            throw new InvalidDataException("SignScan did not return exactly one requested attestation.");
        var row = rows[0];
        var chain = ReadNumber(row, "chainId");
        if (row.GetProperty("id").GetString() != id || row.GetProperty("mode").GetString() != "onchain" ||
            row.GetProperty("chainType").GetString() != "evm" || chain is null or <= 0 ||
            id != "onchain_evm_" + Number(chain.Value) + "_" + row.GetProperty("attestationId").GetString())
            throw new InvalidDataException("SignScan returned a different attestation or chain identity.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["attestationId"] = id,
            ["chainId"] = chain.Value,
            ["schemaId"] = row.GetProperty("schema").GetProperty("id").GetString()!,
            ["transactionHash"] = row.GetProperty("transactionHash").GetString()!,
            ["attester"] = row.GetProperty("attester").GetString()!,
            ["attestTimestampUnixMilliseconds"] = ReadNumber(row, "attestTimestamp") ??
                throw new InvalidDataException("SignScan omitted the attestation timestamp."),
            ["validUntilUnixSeconds"] = ReadNumber(row, "validUntil")!,
            ["revoked"] = row.GetProperty("revoked").GetBoolean(),
            ["revokeTimestampUnixMilliseconds"] = ReadNumber(row, "revokeTimestamp")!,
            ["recipientsJson"] = row.GetProperty("recipients").GetRawText(),
            ["attestationJson"] = row.GetRawText()
        };
        return new NativeRecord(Source, id, fields);
    }

    private static long? ReadNumber(JsonElement row, string field)
    {
        var value = row.GetProperty(field);
        if (value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number >= 0)
            return number;
        if (value.ValueKind == JsonValueKind.String &&
            long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out number))
            return number;
        throw new InvalidDataException("SignScan returned an invalid integer.");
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The SignScan attestation read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested SignScan attestation could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide SignScan onchain EVM attestation IDs.");
        connection.RequireOnly("attestationIds");
        var input = connection.Require("attestationIds");
        if (input.Length > MaxAttestations * 103)
            throw new ArgumentException("Supply up to 16 SignScan onchain EVM attestation IDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxAttestations || ids.Any(id => !IsAttestationId(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated SignScan onchain EVM attestation IDs.");
        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Endpoint.AbsoluteUri + "|" + string.Join(",", ids))));
        return new Settings(ids, scope);
    }

    private static bool IsAttestationId(string value)
    {
        var parts = value.Split('_');
        return parts is ["onchain", "evm", var chain, var hex] &&
            long.TryParse(chain, NumberStyles.None, CultureInfo.InvariantCulture, out var chainId) && chainId > 0 &&
            Number(chainId) == chain && hex.Length is >= 3 and <= 66 &&
            hex.StartsWith("0x", StringComparison.Ordinal) &&
            hex.AsSpan(2).IndexOfAnyExcept("0123456789abcdef") < 0;
    }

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
                throw new ArgumentException("The SignScan cursor does not belong to this attestation selection.");
            return offset;
        }
    }
}
