#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using static NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.EvmNativeLogReader;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

/// <summary>Reads approved ERC-7579 validator bytecode and metadata from a caller-owned ZKsync OS deployment.</summary>
public sealed class ZkSyncSsoNativeValidatorReader : INativeDataQueryProvider
{
    private const string Source = "zksync-sso-finalized-validators";
    private const string IsValidatorCall = "0xecd059610000000000000000000000000000000000000000000000000000000000000001";

    public ProviderType NativeDataProviderType => ProviderType.ZkSyncSSOOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            var block = await VerifyNetworkAsync(reader, settings, token);
            await ReadValidatorAsync(reader, settings, settings.Modules[0], block, token);
            return [new NativeDataSource(Source, "finalized ZKsync SSO validator metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the finalized ZKsync SSO validator source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Modules.Length, start + Math.Min(pageSize, 4));
            var block = await VerifyNetworkAsync(reader, settings, token);
            var records = new List<NativeRecord>(end - start);
            foreach (var module in settings.Modules[start..end])
                records.Add(await ReadValidatorAsync(reader, settings, module, block, token));

            var confirmed = await RpcAsync(reader, "eth_getBlockByNumber", [Quantity(block.Number), false], token);
            if (ReadHash(confirmed.GetProperty("hash")) != block.Hash)
                throw new InvalidDataException("The finalized block identity changed during the validator read.");
            var next = end < settings.Modules.Length ? settings.Scope + ":" + Number(end) : null;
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
                BaseAddress = settings.Endpoint,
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The ZKsync SSO validator read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested ZKsync SSO validator could not be read.");
        }
    }

    private static async Task<(long Number, string Hash)> VerifyNetworkAsync(HttpClient client, Settings settings,
        CancellationToken token)
    {
        if (ReadQuantity(await RpcAsync(client, "eth_chainId", [], token)) != settings.ChainId)
            throw new InvalidDataException("The node is outside the configured ZKsync OS network.");
        var genesis = await RpcAsync(client, "eth_getBlockByNumber", ["0x0", false], token);
        if (ReadQuantity(genesis.GetProperty("number")) != 0 || ReadHash(genesis.GetProperty("hash")) != settings.GenesisHash)
            throw new InvalidDataException("The ZKsync OS genesis hash differs from the configured network.");
        var block = await RpcAsync(client, "eth_getBlockByNumber", ["finalized", false], token);
        return (ReadQuantity(block.GetProperty("number")), ReadHash(block.GetProperty("hash")));
    }

    private static async Task<NativeRecord> ReadValidatorAsync(HttpClient client, Settings settings,
        Module module, (long Number, string Hash) block, CancellationToken token)
    {
        var at = Quantity(block.Number);
        var code = (await RpcAsync(client, "eth_getCode", [module.Address, at], token)).GetString();
        if (code is not { Length: > 2 and <= 131074 } || !code.StartsWith("0x", StringComparison.Ordinal))
            throw new InvalidDataException("The finalized validator bytecode is missing or too large.");
        var bytes = Convert.FromHexString(code.AsSpan(2));
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (digest != module.Sha256)
            throw new InvalidDataException("The finalized validator bytecode differs from the approved digest.");
        var supports = await RpcAsync(client, "eth_call", [new { to = module.Address, data = IsValidatorCall }, at], token);
        if (supports.GetString() != "0x0000000000000000000000000000000000000000000000000000000000000001")
            throw new InvalidDataException("The approved SSO contract does not report the ERC-7579 validator module type.");
        return new NativeRecord(Source, module.Address, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = "ZKsync SSO validator " + module.Address,
            ["ZkSyncSsoContractAddress"] = module.Address,
            ["ZkSyncSsoChainId"] = settings.ChainId,
            ["ZkSyncSsoModuleType"] = "validator",
            ["ZkSyncSsoBytecodeSha256"] = digest,
            ["ZkSyncSsoFinalizedBlock"] = block.Number,
            ["ZkSyncSsoFinalizedBlockHash"] = block.Hash
        });
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide a ZKsync OS endpoint and the approved validator identities.");
        connection.RequireOnly("rpcUrl", "chainId", "genesisHash", "modules");
        var rpc = connection.Require("rpcUrl");
        if (rpc.Length > 512 || !Uri.TryCreate(rpc, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttps &&
                !(NativeConnectionGuard.AllowPrivate && endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)) ||
            endpoint.Host.Length == 0 || endpoint.AbsolutePath != "/" || endpoint.UserInfo.Length != 0 ||
            endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0)
            throw new NativeConnectionRefusedException("Provide an exact HTTPS ZKsync OS RPC origin.");
        var chain = connection.Require("chainId");
        var genesis = connection.Require("genesisHash");
        if (!long.TryParse(chain, NumberStyles.None, CultureInfo.InvariantCulture, out var chainId) || chainId <= 0 ||
            !Hex(genesis, 64, "0x"))
            throw new NativeConnectionRefusedException("Provide a positive chain ID and lowercase 32-byte genesis hash.");
        var input = connection.Require("modules");
        if (input.Length > 2048)
            throw new NativeConnectionRefusedException("Provide up to eight exact approved validators.");
        try
        {
            using var doc = JsonDocument.Parse(input, new JsonDocumentOptions { MaxDepth = 4 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() is < 1 or > 8)
                throw new NativeConnectionRefusedException("Provide a JSON array of one to eight validator identities.");
            var modules = root.EnumerateArray().Select(ReadModule).OrderBy(item => item.Address, StringComparer.Ordinal).ToArray();
            if (modules.Select(item => item.Address).Distinct(StringComparer.Ordinal).Count() != modules.Length)
                throw new NativeConnectionRefusedException("Choose distinct ERC-7579 validator addresses.");
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { Endpoint = endpoint.AbsoluteUri, ChainId = chainId, GenesisHash = genesis, Modules = modules })));
            return new Settings(endpoint, chainId, genesis, modules, scope);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException ||
            error is InvalidOperationException and not NativeConnectionRefusedException)
        {
            throw new NativeConnectionRefusedException("Each validator requires a lowercase address and a reviewed runtime SHA-256.");
        }
    }

    private static Module ReadModule(JsonElement row)
    {
        if (row.EnumerateObject().Count() != 2)
            throw new NativeConnectionRefusedException("Each validator must contain two identity fields.");
        var address = row.GetProperty("address").GetString();
        var hash = row.GetProperty("runtimeSha256").GetString();
        if (!Hex(address, 40, "0x") || !Hex(hash, 64, ""))
            throw new NativeConnectionRefusedException("Provide a lowercase 20-byte address and a lowercase SHA-256 digest.");
        return new Module(address!, hash!);
    }

    private static bool Hex(string? value, int count, string prefix) => value != null &&
        value.Length == count + prefix.Length && value.StartsWith(prefix, StringComparison.Ordinal) &&
        value.AsSpan(prefix.Length).IndexOfAnyExcept("0123456789abcdef") < 0;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Module(string Address, string Sha256);

    private sealed record Settings(Uri Endpoint, long ChainId, string GenesisHash, Module[] Modules, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Modules.Length)
                throw new ArgumentException("The ZKsync SSO cursor does not belong to this source selection.");
            return offset;
        }
    }
}
