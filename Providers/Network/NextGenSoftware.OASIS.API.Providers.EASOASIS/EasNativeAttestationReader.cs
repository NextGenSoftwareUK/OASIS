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

namespace NextGenSoftware.OASIS.API.Providers.EASOASIS;

/// <summary>Reads exact Ethereum attestations through the official EASScan index.</summary>
public sealed class EasNativeAttestationReader : INativeDataQueryProvider
{
    private const string Source = "attestations";
    private const int MaxAttestations = 16;
    private static readonly Uri Endpoint = new("https://easscan.org/graphql");
    public ProviderType NativeDataProviderType => ProviderType.EASOASIS;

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
            return [new NativeDataSource(Source, "Ethereum Attestation Service onchain attestations")];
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
        const string query = "query Attestation($uid: String!) { attestations(where:{id:{equals:$uid}},take:2) { id schemaId attester recipient txid time expirationTime revoked revocationTime } }";
        using var response = await client.PostAsJsonAsync(Endpoint, new { query, variables = new { uid = id } }, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = document.RootElement;
        if (root.TryGetProperty("errors", out _))
            throw new InvalidDataException("EASScan rejected the attestation query.");
        var records = root.GetProperty("data").GetProperty("attestations");
        if (records.GetArrayLength() != 1)
            throw new InvalidDataException("EASScan did not return the requested attestation.");
        var row = records[0];
        var schemaId = ReadHex(row, "schemaId", 32);
        if (ReadHex(row, "id", 32) != id)
            throw new InvalidDataException("EASScan returned a different attestation UID.");
        return new NativeRecord(Source, id, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["attestationUid"] = id,
            ["schemaUid"] = schemaId,
            ["attester"] = ReadHex(row, "attester", 20),
            ["recipient"] = ReadHex(row, "recipient", 20),
            ["transactionHash"] = ReadHex(row, "txid", 32),
            ["timeUnixSeconds"] = row.GetProperty("time").GetInt64(),
            ["expirationUnixSeconds"] = row.GetProperty("expirationTime").GetInt64(),
            ["revoked"] = row.GetProperty("revoked").GetBoolean(),
            ["revocationUnixSeconds"] = row.GetProperty("revocationTime").GetInt64()
        });
    }

    private static string ReadHex(JsonElement row, string name, int size)
    {
        var value = row.GetProperty(name).GetString()?.ToLowerInvariant();
        return value != null && IsHex(value, size)
            ? value : throw new InvalidDataException("EASScan returned invalid hexadecimal attestation metadata.");
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 64 * 1024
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The EAS attestation read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Ethereum attestation could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide Ethereum attestation UIDs.");
        connection.RequireOnly("attestationUids");
        var input = connection.Require("attestationUids");
        if (input.Length > MaxAttestations * 67)
            throw new ArgumentException("Supply up to 16 Ethereum attestation UIDs.");
        var ids = input.Split(',', StringSplitOptions.TrimEntries).Select(id => id.ToLowerInvariant()).ToArray();
        if (ids.Length > MaxAttestations || ids.Any(id => !IsHex(id, 32)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new ArgumentException("Supply distinct comma-separated 32-byte Ethereum attestation UIDs.");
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
                throw new ArgumentException("The EAS cursor does not belong to this attestation selection.");
            return offset;
        }
    }
}
