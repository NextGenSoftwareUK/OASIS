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

namespace NextGenSoftware.OASIS.API.Providers.PolkadotOASIS;

/// <summary>Reads native SCALE extrinsics from a finalized Substrate block range.</summary>
public sealed class SubstrateNativeExtrinsicReader(ProviderType provider) : INativeDataQueryProvider
{
    private const string Source = "finalized-extrinsics";
    private const int MaxBlocksPerPage = 4;
    public ProviderType NativeDataProviderType { get; } = provider;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Genesis;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, (_, _, _) =>
            Task.FromResult<IReadOnlyList<NativeDataSource>>([new NativeDataSource(Source, "finalized Substrate extrinsics")]),
            cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select finalized extrinsics and a page size from 1 to 1000.");

            var (height, position) = settings.Resume(continuationToken);
            var records = new List<NativeRecord>();
            var stop = Math.Min(settings.To, height + MaxBlocksPerPage - 1);
            for (; height <= stop; height++, position = 0)
            {
                var hash = ReadHash(await RpcAsync(client, "chain_getBlockHash", [height], token));
                var result = await RpcAsync(client, "chain_getBlock", [hash], token);
                var block = result.GetProperty("block");
                var header = block.GetProperty("header");
                if (ReadHeight(header) != height)
                    throw new InvalidDataException("The node returned a different block height.");
                var root = ReadHash(header.GetProperty("extrinsicsRoot"));
                var extrinsics = block.GetProperty("extrinsics");
                if (position > 0 && position >= extrinsics.GetArrayLength())
                    throw new InvalidDataException("The continuation points outside the finalized block.");

                for (; position < extrinsics.GetArrayLength(); position++)
                {
                    token.ThrowIfCancellationRequested();
                    if (records.Count == pageSize)
                        return new NativeRecordPage(records, settings.Cursor(height, position));
                    records.Add(ReadExtrinsic(extrinsics[position], hash, root, height, position));
                }
                if (records.Count == pageSize)
                {
                    height++;
                    return new NativeRecordPage(records, height <= settings.To ? settings.Cursor(height, 0) : null);
                }
            }
            return new NativeRecordPage(records, height <= settings.To ? settings.Cursor(height, 0) : null);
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

    private static NativeRecord ReadExtrinsic(JsonElement value, string hash, string root, long height, int position)
    {
        var encoded = value.GetString();
        if (encoded is not { Length: >= 6 } || !encoded.StartsWith("0x", StringComparison.Ordinal) ||
            encoded.Length % 2 != 0 || !encoded.Skip(2).All(Uri.IsHexDigit))
            throw new InvalidDataException("The node returned malformed SCALE bytes.");
        var compactPrefix = byte.Parse(encoded.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var prefixBytes = (compactPrefix & 3) switch { 0 => 1, 1 => 2, 2 => 4, _ => (compactPrefix >> 2) + 5 };
        if (encoded.Length < (prefixBytes + 2) * 2)
            throw new InvalidDataException("The extrinsic does not contain its SCALE format byte.");
        var format = byte.Parse(encoded.AsSpan(2 + prefixBytes * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new NativeRecord(Source, hash + ":" + Number(position), new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["blockHash"] = hash, ["blockNumber"] = height, ["extrinsicsRoot"] = root,
            ["extrinsicIndex"] = (long)position, ["encodedSize"] = (long)(encoded.Length - 2) / 2,
            ["formatVersion"] = (long)(format & 63), ["preamble"] = (long)(format >> 6),
            ["scaleHex"] = encoded
        });
    }

    private static long ReadHeight(JsonElement header)
    {
        var text = header.GetProperty("number").GetString();
        if (text is not { Length: >= 3 } || !text.StartsWith("0x", StringComparison.Ordinal) ||
            !long.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var height) || height < 0)
            throw new InvalidDataException("The node returned an invalid Substrate block height.");
        return height;
    }

    private async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 16 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            if (ReadHash(await RpcAsync(client, "chain_getBlockHash", [0], token)) != settings.Genesis)
                throw new NativeConnectionRefusedException("The node reported a different genesis hash.");
            var head = ReadHash(await RpcAsync(client, "chain_getFinalizedHead", [], token));
            var header = await RpcAsync(client, "chain_getHeader", [head], token);
            if (ReadHeight(header) < settings.To)
                throw new NativeConnectionRefusedException("The requested block range has not finalized.");
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Substrate transaction read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested L1-settled Substrate transaction could not be read.");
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
            throw new InvalidDataException("The Substrate node did not complete the read request.");
        return result.Clone();
    }

    private Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a Substrate node, genesis hash and block range.");
        connection.RequireOnly("rpcUrl", "genesisHash", "fromBlock", "toBlock");
        if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
            !(endpoint.Scheme == Uri.UriSchemeHttps ||
                (endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
            throw new NativeConnectionRefusedException("Provide an HTTPS Substrate JSON-RPC endpoint.");

        var genesis = connection.Require("genesisHash").ToLowerInvariant();
        if (NativeDataProviderType is not (ProviderType.PolkadotOASIS or ProviderType.BittensorOASIS or ProviderType.ChainflipOASIS) || !ValidHash(genesis))
            throw new NativeConnectionRefusedException("Specify a supported Substrate connection with a 32-byte genesis hash.");
        if (NativeDataProviderType == ProviderType.ChainflipOASIS &&
            !string.Equals(genesis, "0x8b8c140b0af9db70686583e3f6bf2a59052bfe9584b97d20c45068281e976eb9", StringComparison.OrdinalIgnoreCase))
            throw new NativeConnectionRefusedException("Select the Chainflip Berghain mainnet genesis hash.");
        if (!long.TryParse(connection.Require("fromBlock"), NumberStyles.None, CultureInfo.InvariantCulture, out var from) ||
            !long.TryParse(connection.Require("toBlock"), NumberStyles.None, CultureInfo.InvariantCulture, out var to) ||
            from < 1 || to < from || to > uint.MaxValue || to - from >= 32)
            throw new ArgumentException("Specify a range of up to 32 positive finalized block heights.");

        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(genesis + "|" + Number(from) + "|" + Number(to))));
        return new Settings(endpoint, genesis, from, to, scope);
    }

    private static bool ValidHash(string? value) => value is { Length: 66 } &&
        value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && value.Skip(2).All(Uri.IsHexDigit);

    private static string ReadHash(JsonElement element)
    {
        var value = element.GetString();
        if (!ValidHash(value))
            throw new InvalidDataException("Expected a 32-byte Substrate hash.");
        return value!.ToLowerInvariant();
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Genesis, long From, long To, string Scope)
    {
        internal string Cursor(long height, int offset) => Scope + ":" + Number(height) + ":" + Number(offset);

        internal (long Height, int Offset) Resume(string? cursor)
        {
            if (cursor == null)
                return (From, 0);
            if (cursor.Length is < 68 or > 90 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal))
                throw new ArgumentException("The cursor does not belong to this Substrate range.");
            var pair = cursor[65..].Split(':');
            if (pair.Length != 2 ||
                !long.TryParse(pair[0], NumberStyles.None, CultureInfo.InvariantCulture, out var height) ||
                !int.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                height < From || height > To || offset < 0 || (height == From && offset == 0))
                throw new ArgumentException("The cursor points outside this Substrate range.");
            return (height, offset);
        }
    }
}
