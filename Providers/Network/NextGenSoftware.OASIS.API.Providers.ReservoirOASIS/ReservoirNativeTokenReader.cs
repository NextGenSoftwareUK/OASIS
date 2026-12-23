#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Numerics;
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

namespace NextGenSoftware.OASIS.API.Providers.ReservoirOASIS;

/// <summary>Reads exact token metadata from a caller-owned Reservoir v7 indexer.</summary>
public sealed class ReservoirNativeTokenReader : INativeDataQueryProvider
{
    internal const string Source = "reservoir-indexed-tokens";
    public ProviderType NativeDataProviderType => ProviderType.ReservoirOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await ReadTokenAsync(reader, settings, settings.TokenIds[0], token);
            return [new NativeDataSource(Source, "Reservoir indexed tokens")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Reservoir indexed token source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.TokenIds.Length, start + pageSize);
            var records = await Task.WhenAll(settings.TokenIds[start..end].Select(
                id => ReadTokenAsync(reader, settings, id, token)));
            var next = end < settings.TokenIds.Length ? settings.Scope + ":" + Number(end) : null;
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

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
            handler.UseProxy = false;
            handler.UseCookies = false;
            using var reader = new HttpClient(handler) { MaxResponseContentBufferSize = 256 * 1024 };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            await NativeConnectionGuard.EnsurePublicHostAsync(settings.Endpoint.IdnHost, token);
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Reservoir indexed token read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Reservoir indexed token could not be read.");
        }
    }

    private static async Task<NativeRecord> ReadTokenAsync(HttpClient client, Settings settings, string id, CancellationToken token)
    {
        var key = settings.Contract + ":" + id;
        var uri = new Uri(settings.Endpoint, "tokens/v7?tokens=" + Uri.EscapeDataString(key));
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (settings.ApiKey != null)
            request.Headers.Add("x-api-key", settings.ApiKey);
        if (settings.AccessToken != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.AccessToken);
        using var result = await client.SendAsync(request, token);
        result.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await result.Content.ReadAsByteArrayAsync(token),
            new JsonDocumentOptions { MaxDepth = 24 });
        var tokens = document.RootElement.GetProperty("tokens");
        if (tokens.GetArrayLength() != 1)
            throw new InvalidDataException("Reservoir did not return one record for the exact token identity.");
        var row = tokens[0].GetProperty("token");
        var kind = row.GetProperty("kind").GetString();
        if (row.GetProperty("contract").GetString() != settings.Contract ||
            row.GetProperty("tokenId").GetString() != id || kind is not ("erc721" or "erc1155"))
            throw new InvalidDataException("The native Reservoir token differs from the exact requested identity.");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = row.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                ? name.GetString()! : "Reservoir indexed token " + id,
            ["ReservoirTokenId"] = id,
            ["ReservoirTokenContract"] = settings.Contract,
            ["ReservoirTokenKind"] = kind
        };
        return new NativeRecord(Source, key, fields);
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide an owned Reservoir indexer origin, contract and token IDs.");
        connection.RequireOnly("endpoint", "contract", "tokenIds", "apiKey", "accessToken");
        var rawEndpoint = connection.Require("endpoint");
        if (!Uri.TryCreate(rawEndpoint, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttps &&
                !(NativeConnectionGuard.AllowPrivate && endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp)) ||
            endpoint.UserInfo.Length != 0 || endpoint.PathAndQuery != "/" || endpoint.Fragment.Length != 0)
            throw new NativeConnectionRefusedException("Provide a credential-free HTTPS Reservoir indexer origin.");
        var contract = connection.Require("contract").ToLowerInvariant();
        if (contract.Length != 42 || !contract.StartsWith("0x", StringComparison.Ordinal) ||
            contract.AsSpan(2).ContainsAnyExcept("0123456789abcdef"))
            throw new NativeConnectionRefusedException("Provide one EVM token contract address.");

        var raw = connection.Require("tokenIds");
        if (raw.Length > 640)
            throw new NativeConnectionRefusedException("Provide up to eight exact token IDs.");
        var keys = raw.Split(',', StringSplitOptions.TrimEntries);
        if (keys.Length is < 1 or > 8 || keys.Any(key => key.Length is < 1 or > 78 ||
            (key.Length > 1 && key[0] == '0') ||
            !BigInteger.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
            id.Sign < 0 || id.GetByteCount(isUnsigned: true) > 32) ||
            keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
            throw new NativeConnectionRefusedException("Choose distinct canonical uint256 token IDs.");
        Array.Sort(keys, StringComparer.Ordinal);

        var apiKey = connection.Optional("apiKey");
        var accessToken = connection.Optional("accessToken");
        if ((apiKey != null && !IsCredential(apiKey)) || (accessToken != null && !IsCredential(accessToken)))
            throw new NativeConnectionRefusedException("Provide valid optional Reservoir reader credentials.");
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            endpoint.AbsoluteUri + "|" + contract + "|" + string.Join(",", keys))));
        return new Settings(endpoint, contract, keys, scope, apiKey, accessToken);
    }

    private static bool IsCredential(string value) =>
        value.Length is > 0 and <= 2048 && value.All(character => character is >= '!' and <= '~');

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Contract, string[] TokenIds, string Scope, string? ApiKey, string? AccessToken)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= TokenIds.Length)
                throw new ArgumentException("The Reservoir token cursor does not belong to this source selection.");
            return offset;
        }
    }
}
