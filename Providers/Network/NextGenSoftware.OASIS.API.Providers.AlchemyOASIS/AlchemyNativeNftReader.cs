#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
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

namespace NextGenSoftware.OASIS.API.Providers.AlchemyOASIS;

/// <summary>Reads caller-selected Ethereum ERC-721 token metadata from Alchemy.</summary>
public sealed class AlchemyNativeNftReader : INativeDataQueryProvider
{
    internal const string Source = "alchemy-ethereum-erc721";
    public ProviderType NativeDataProviderType => ProviderType.AlchemyOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return AlchemyPublicNftQuerySource.Origin;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await AlchemyPublicNftQuerySource.ReadMetadataAsync(reader, settings.ApiKey, settings.Contract, settings.TokenIds[0],
                cacheOnly: true, token);
            return [new NativeDataSource(Source, "Ethereum ERC-721 metadata from Alchemy")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Alchemy ERC-721 token source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.TokenIds.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var id in settings.TokenIds[start..end])
            {
                var tokenMetadata = await AlchemyPublicNftQuerySource.ReadMetadataAsync(reader, settings.ApiKey,
                    settings.Contract, id, cacheOnly: true, token);
                var key = settings.Contract + ":" + id;
                var fields = new Dictionary<string, object>
                {
                    ["name"] = OptionalString(tokenMetadata, "name") ?? key,
                    ["AlchemyNftContractAddress"] = settings.Contract,
                    ["AlchemyNftTokenId"] = id,
                    ["AlchemyNftTokenType"] = "ERC721"
                };
                if (OptionalString(tokenMetadata.GetProperty("contract"), "symbol") is { } symbol)
                    fields["AlchemyNftSymbol"] = symbol;
                if (OptionalString(tokenMetadata, "description") is { } description)
                    fields["description"] = description;
                records.Add(new NativeRecord(Source, key, fields));
            }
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
            using var reader = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 256 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Alchemy ERC-721 token read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Alchemy ERC-721 token could not be read.");
        }
    }

    private static string? OptionalString(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide an Ethereum NFT contract and token IDs.");
        connection.RequireOnly("contractAddress", "tokenIds", "apiKey");
        var contract = connection.Require("contractAddress").ToLowerInvariant();
        var rawIds = connection.Require("tokenIds");
        var apiKey = connection.Optional("apiKey") ?? "demo";
        if (contract.Length != 42 || !contract.StartsWith("0x", StringComparison.Ordinal) ||
            !contract[2..].All(Uri.IsHexDigit))
            throw new NativeConnectionRefusedException("Provide a 20-byte Ethereum ERC-721 contract address.");
        if (apiKey.Length > 128 || apiKey.Any(character => !char.IsAsciiLetterOrDigit(character) &&
            character is not ('-' or '_')))
            throw new NativeConnectionRefusedException("Provide a valid Alchemy API key.");
        if (rawIds.Length > 640)
            throw new NativeConnectionRefusedException("Provide up to eight decimal ERC-721 token IDs.");
        var entries = rawIds.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Provide up to eight decimal ERC-721 token IDs.");
        var ids = new BigInteger[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (!BigInteger.TryParse(entries[index], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                id.Sign < 0 || id.GetBitLength() > 256)
                throw new NativeConnectionRefusedException("Token IDs must be unsigned 256-bit decimal integers.");
            ids[index] = id;
        }
        if (ids.Distinct().Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose distinct ERC-721 token IDs.");
        Array.Sort(ids);
        var tokens = ids.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray();
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contract + ":" + string.Join(",", tokens))));
        return new Settings(contract, tokens, apiKey, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string Contract, string[] TokenIds, string ApiKey, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= TokenIds.Length)
                throw new ArgumentException("The Alchemy token cursor does not belong to this source selection.");
            return offset;
        }
    }
}
