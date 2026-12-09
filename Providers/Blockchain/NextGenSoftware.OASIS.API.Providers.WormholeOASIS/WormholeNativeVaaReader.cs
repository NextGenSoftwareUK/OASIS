#nullable enable
using System;
using System.Buffers.Binary;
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

namespace NextGenSoftware.OASIS.API.Providers.WormholeOASIS;

/// <summary>Imports original signed VAA envelopes from the public Wormhole archive.</summary>
public sealed class WormholeNativeVaaReader : INativeDataQueryProvider
{
    private const string Source = "signed-vaas";
    private const int MaxVaas = 16;
    private static readonly Uri Endpoint = new("https://api.wormholescan.io/");
    public ProviderType NativeDataProviderType => ProviderType.WormholeOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return Endpoint.AbsoluteUri + "#" + Number(settings.Chain) + "/" + settings.Address;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadVaaAsync(client, settings, settings.Ids[0], token);
            return [new NativeDataSource(Source, "Wormhole native signed VAA envelopes")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the signed VAAs source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Ids.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadVaaAsync(client, settings, settings.Ids[index], token));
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

    private static async Task<NativeRecord> ReadVaaAsync(HttpClient client, Settings settings, ulong sequence, CancellationToken token)
    {
        var key = Number(settings.Chain) + "/" + settings.Address + "/" + SequenceText(sequence);
        using var response = await client.GetAsync(new Uri(Endpoint, "v1/signed_vaa/" + key), token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var base64 = document.RootElement.GetProperty("vaaBytes").GetString();
        if (base64 == null)
            throw new InvalidDataException("Wormholescan omitted the signed VAA.");
        var bytes = Convert.FromBase64String(base64);
        return DecodeVaa(bytes, settings, sequence, key, base64);
    }

    private static NativeRecord DecodeVaa(byte[] bytes, Settings settings, ulong sequence, string key, string base64)
    {
        const int headerLength = 6;
        const int signatureLength = 66;
        const int bodyLength = 51;
        if (bytes.Length < headerLength + signatureLength + bodyLength || bytes[0] != 1 || bytes[5] == 0)
            throw new InvalidDataException("The Wormhole VAA header is malformed or unsupported.");
        var count = bytes[5];
        var start = headerLength + count * signatureLength;
        if (bytes.Length < start + bodyLength)
            throw new InvalidDataException("The Wormhole VAA signatures or message body are truncated.");
        for (var i = 1; i < count; i++)
            if (bytes[headerLength + i * signatureLength] <= bytes[headerLength + (i - 1) * signatureLength])
                throw new InvalidDataException("The VAA guardian indexes are duplicated or out of order.");

        var body = bytes.AsSpan(start);
        if (BinaryPrimitives.ReadUInt16BigEndian(body[8..]) != settings.Chain ||
            BinaryPrimitives.ReadUInt64BigEndian(body[42..]) != sequence ||
            !Convert.ToHexString(body.Slice(10, 32)).Equals(settings.Address, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The signed VAA body does not match the requested emitter and sequence.");
        return new NativeRecord(Source, key, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["emitterChain"] = (long)settings.Chain,
            ["emitterAddress"] = settings.Address,
            ["sequence"] = SequenceText(sequence),
            ["guardianSetIndex"] = (long)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1)),
            ["guardianSignatureCount"] = (long)count,
            ["timestampUnixSeconds"] = (long)BinaryPrimitives.ReadUInt32BigEndian(body),
            ["nonce"] = (long)BinaryPrimitives.ReadUInt32BigEndian(body[4..]),
            ["consistencyLevel"] = (long)body[50],
            ["payloadBase64"] = Convert.ToBase64String(body[51..]),
            ["vaaBase64"] = base64
        });
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 512 * 1024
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Wormhole VAA read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or OverflowException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Wormhole signed VAA could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Wormhole emitter chain, address and sequences.");
        connection.RequireOnly("emitterChain", "emitterAddress", "sequences");
        if (!ushort.TryParse(connection.Require("emitterChain"), NumberStyles.None, CultureInfo.InvariantCulture, out var chain) || chain == 0)
            throw new ArgumentException("Supply a positive 16-bit Wormhole emitter chain ID.");
        var address = connection.Require("emitterAddress").ToLowerInvariant();
        if (address.StartsWith("0x", StringComparison.Ordinal))
            address = address[2..];
        if (address.Length != 64 || address.AsSpan().IndexOfAnyExcept("0123456789abcdef") >= 0)
            throw new ArgumentException("Supply a 32-byte hexadecimal Wormhole emitter address.");
        var input = connection.Require("sequences");
        if (input.Length > MaxVaas * 21)
            throw new ArgumentException("Supply up to 16 unsigned VAA sequence numbers.");
        var parts = input.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length > MaxVaas)
            throw new ArgumentException("Supply up to 16 unsigned VAA sequence numbers.");
        var ids = parts.Select(part => ulong.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        if (ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Supply distinct VAA sequence numbers.");
        Array.Sort(ids);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            Number(chain) + "|" + address + "|" + string.Join(",", ids.Select(SequenceText)))));
        return new Settings(chain, address, ids, scope);
    }

    private static string SequenceText(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(ushort Chain, string Address, ulong[] Ids, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Ids.Length)
                throw new ArgumentException("The Wormhole cursor does not belong to this VAA selection.");
            return offset;
        }
    }
}
