#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

/// <summary>Reads finalized application logs through the caller's JSON-RPC node without signing or sending transactions.</summary>
public sealed class EvmNativeLogReader(ProviderType provider) : INativeDataQueryProvider
{
    private const int MaximumBlocks = 128;
    private const int MaximumLogs = 5000;
    private const string SafeFactoryV130 = "0xa6b71e26c5e0845f74c812102ca7114b6a896ab2";
    private const string SafeFactoryV141 = "0x4e1dcf7ad4e460cfd30791ccc4f9c8a4f820ec67";
    private const string SafeProxyCreationTopic = "0x4f51faf6c4561ff95f067657e43439f0f856d97c04d9ec9070a6199ad418e235";

    private const string CargoGems = "0x30b1efb052205e6ca3c4888c3c50c5b339cc0602";
    private const string Erc20TransferTopic = "0xddf252ad1be2c89b69c2b068fc378daa952ba7f163c4a11628f55a4df523b3ef";

    public ProviderType NativeDataProviderType { get; } = provider;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = CaptureSettings(connection);
        return "eip155:" + settings.Chain.ToString(CultureInfo.InvariantCulture);
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadLogsAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await VerifyChainAndRangeAsync(settings, client, token);
            return [new NativeDataSource(settings.Contract, settings.BlockHash == null ? "finalized contract logs" : "block-pinned contract logs")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadLogsAsync(connection, async (settings, client, token) =>
        {
            if (!string.Equals(sourceName, settings.Contract, StringComparison.Ordinal) || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the supplied contract and a page size from 1 to 1000.");
            var after = Cursor(continuationToken);

            await VerifyChainAndRangeAsync(settings, client, token);
            var filter = settings.BlockHash == null
                ? (object)new { address = settings.Contract, fromBlock = Quantity(settings.From), toBlock = Quantity(settings.To) }
                : new { address = settings.Contract, blockHash = settings.BlockHash };
            var safe = NativeDataProviderType == ProviderType.SafeOASIS;
            var cargo = NativeDataProviderType == ProviderType.CargoOASIS;
            if (safe || cargo)
                filter = new { address = settings.Contract, fromBlock = Quantity(settings.From),
                    toBlock = Quantity(settings.To), topics = new[] { safe ? SafeProxyCreationTopic : Erc20TransferTopic } };
            var rootstock = NativeDataProviderType == ProviderType.RootstockOASIS;
            var rows = rootstock
                ? await ReadRootstockLogsAsync(settings, client, token)
                : (await RpcAsync(client, "eth_getLogs", [filter], token, retryTransient: cargo)).EnumerateArray().ToArray();
            if (rows.Count > MaximumLogs)
                throw new InvalidDataException("The range exceeds 5,000 logs. Narrow the block range.");

            var identities = new HashSet<(long Block, long Index)>();
            var logs = new List<(long Block, long Index, NativeRecord Record)>();
            foreach (var log in rows)
            {
                token.ThrowIfCancellationRequested();
                var block = ReadQuantity(log.GetProperty("blockNumber"));
                var index = ReadQuantity(log.GetProperty("logIndex"));
                var blockHash = ReadHash(log.GetProperty("blockHash"));
                var removed = rootstock
                    ? log.TryGetProperty("removed", out var flag) && flag.GetBoolean()
                    : log.GetProperty("removed").GetBoolean();
                if (block < settings.From || block > settings.To || removed ||
                    !string.Equals(log.GetProperty("address").GetString(), settings.Contract, StringComparison.OrdinalIgnoreCase) ||
                    (settings.BlockHash != null && blockHash != settings.BlockHash) || !identities.Add((block, index)))
                    throw new InvalidDataException("The node returned unexpected, removed or duplicate contract logs.");
                if ((block, index).CompareTo(after) <= 0)
                    continue;

                var transaction = ReadHash(log.GetProperty("transactionHash"));
                var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["address"] = settings.Contract,
                    ["transactionHash"] = transaction,
                    ["blockHash"] = blockHash,
                    ["blockNumber"] = block,
                    ["logIndex"] = index,
                    ["topicsJson"] = log.GetProperty("topics").GetRawText(),
                    ["data"] = log.GetProperty("data").GetString()!
                };
                if (safe)
                    ProjectSafeDeployment(settings.Contract, log.GetProperty("topics"), (string)fields["data"], fields);
                if (cargo)
                    ProjectCargoTransfer(log.GetProperty("topics"), (string)fields["data"], fields);
                var nativeKey = FormattableString.Invariant($"{transaction}:{index}");
                logs.Add((block, index, new NativeRecord(sourceName, nativeKey, fields)));
            }

            var page = logs.OrderBy(log => log.Block).ThenBy(log => log.Index).Take(pageSize).ToArray();
            var next = logs.Count > page.Length ? FormattableString.Invariant($"{page[^1].Block}:{page[^1].Index}") : null;
            return new NativeRecordPage(page.Select(log => log.Record).ToArray(), next);
        }, cancellationToken);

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

    private static void ProjectSafeDeployment(string factory, JsonElement topics, string data, Dictionary<string, object> fields)
    {
        var legacy = factory == SafeFactoryV130;
        if (topics.GetArrayLength() != (legacy ? 1 : 2) || ReadHash(topics[0]) != SafeProxyCreationTopic ||
            !ValidHex(data, legacy ? 128 : 64))
            throw new InvalidDataException("The Safe factory log does not match its deployed ProxyCreation ABI.");

        fields["safeProxy"] = ReadAddressWord(legacy ? data[..66] : ReadHash(topics[1]));
        fields["singleton"] = ReadAddressWord(legacy ? "0x" + data[66..] : data);
    }

    private static void ProjectCargoTransfer(JsonElement topics, string data, Dictionary<string, object> fields)
    {
        if (topics.GetArrayLength() != 3 || ReadHash(topics[0]) != Erc20TransferTopic || !ValidHex(data, 64))
            throw new InvalidDataException("The Cargo Gems log does not match its deployed Transfer ABI.");

        fields["sender"] = ReadAddressWord(ReadHash(topics[1]));
        fields["recipient"] = ReadAddressWord(ReadHash(topics[2]));
        fields["rawAmount"] = new BigInteger(Convert.FromHexString(data[2..]), isUnsigned: true, isBigEndian: true)
            .ToString(CultureInfo.InvariantCulture);
    }

    private static string ReadAddressWord(string word)
    {
        if (!ValidHex(word, 64) || word.AsSpan(2, 24).ContainsAnyExcept('0'))
            throw new InvalidDataException("The log contains an invalid ABI address.");
        return "0x" + word[26..].ToLowerInvariant();
    }

    private static async Task<IReadOnlyList<JsonElement>> ReadRootstockLogsAsync(
        EvmSettings settings, HttpClient client, CancellationToken token)
    {
        // The public Rootstock node serves receipts even when it does not expose eth_getLogs.
        var block = await RpcAsync(client, "eth_getBlockByHash", [settings.BlockHash!, false], token);
        if (ReadHash(block.GetProperty("hash")) != settings.BlockHash ||
            ReadQuantity(block.GetProperty("number")) != settings.From)
            throw new InvalidDataException("The Rootstock block does not match the requested checkpoint.");
        var transactions = block.GetProperty("transactions");
        if (transactions.GetArrayLength() > 64)
            throw new InvalidDataException("The Rootstock checkpoint exceeds 64 transactions.");

        var logs = new List<JsonElement>();
        foreach (var transaction in transactions.EnumerateArray())
        {
            var hash = ReadHash(transaction);
            var receipt = await RpcAsync(client, "eth_getTransactionReceipt", [hash], token);
            if (ReadHash(receipt.GetProperty("transactionHash")) != hash ||
                ReadHash(receipt.GetProperty("blockHash")) != settings.BlockHash)
                throw new InvalidDataException("The Rootstock receipt does not match the checkpoint transaction.");

            foreach (var log in receipt.GetProperty("logs").EnumerateArray())
            {
                if (!string.Equals(log.GetProperty("address").GetString(), settings.Contract, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (ReadHash(log.GetProperty("transactionHash")) != hash || logs.Count == MaximumLogs)
                    throw new InvalidDataException("The Rootstock event identity or result bound is invalid.");
                logs.Add(log);
            }
        }
        return logs;
    }

    private async Task VerifyChainAndRangeAsync(EvmSettings settings, HttpClient client, CancellationToken token)
    {
        var retryTransient = NativeDataProviderType == ProviderType.CargoOASIS;
        if (ReadQuantity(await RpcAsync(client, "eth_chainId", Array.Empty<object>(), token, retryTransient)) != settings.Chain)
            throw new NativeConnectionRefusedException("The RPC node returned a different EVM chain ID.");
        if (settings.BlockHash != null)
        {
            var pinned = await RpcAsync(client, "eth_getBlockByNumber", new object[] { Quantity(settings.To), false }, token);
            if (pinned.ValueKind != JsonValueKind.Object || ReadQuantity(pinned.GetProperty("number")) != settings.To ||
                ReadHash(pinned.GetProperty("hash")) != settings.BlockHash)
                throw new NativeConnectionRefusedException("The RPC node does not have the supplied block hash at that height.");
            return;
        }
        // Opera publishes only Lachesis-finalized blocks and exposes no "finalized" RPC tag.
        var opera = NativeDataProviderType == ProviderType.FantomOASIS;
        var final = await RpcAsync(client, "eth_getBlockByNumber", new object[] { opera ? "latest" : "finalized", false }, token, retryTransient);
        if (opera && (final.ValueKind != JsonValueKind.Object || !final.TryGetProperty("epoch", out var epoch) || ReadQuantity(epoch) < 1))
            throw new NativeConnectionRefusedException("The endpoint did not return a Fantom Opera consensus block.");
        if (final.ValueKind != JsonValueKind.Object || ReadQuantity(final.GetProperty("number")) < settings.To)
            throw new NativeConnectionRefusedException("The requested range must end at a finalized block.");
    }

    internal static async Task<JsonElement> RpcAsync(HttpClient client, string method, object[] parameters,
        CancellationToken token, bool retryTransient = false, double? rateLimitDelaySeconds = null)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var response = await client.PostAsJsonAsync("", new { jsonrpc = "2.0", id = 1, method, @params = parameters }, token);
            if (retryTransient && attempt == 0 && response.StatusCode is
                (HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout))
            {
                var rateLimitDelay = response.StatusCode == HttpStatusCode.TooManyRequests ? rateLimitDelaySeconds : null;
                var retryAfter = response.Headers.RetryAfter;
                var retrySeconds = retryAfter?.Delta?.TotalSeconds ??
                    (rateLimitDelay.HasValue ? (retryAfter?.Date - DateTimeOffset.UtcNow)?.TotalSeconds : null) ?? rateLimitDelay ?? 1;
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(retrySeconds, 0.25, rateLimitDelay ?? 2)), token);
                continue;
            }

            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
            var root = document.RootElement;
            if (root.GetProperty("id").GetInt32() != 1 || root.TryGetProperty("error", out _))
                throw new InvalidDataException("The node rejected the EVM RPC call.");
            return root.GetProperty("result").Clone();
        }
    }

    private async Task<OASISResult<T>> ReadLogsAsync<T>(NativeConnection? connection,
        Func<EvmSettings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = CaptureSettings(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 8 * 1024 * 1024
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The EVM log read timed out.");
        }
        catch (Exception cause) when (cause is HttpRequestException or JsonException or InvalidDataException
            or InvalidOperationException or ArgumentException or FormatException or KeyNotFoundException)
        {
            var message = NativeDataProviderType == ProviderType.CargoOASIS && cause is HttpRequestException { StatusCode: { } status }
                ? $"The Cargo Gems RPC returned HTTP {(int)status}."
                : "The finalized EVM log source could not be read.";
            return Error<T>("NATIVE_IMPORT_READ_FAILED", message);
        }
    }

    private static (long Block, long Index) Cursor(string? value)
    {
        if (value == null)
            return (-1, -1);
        if (value.Length > 40)
            throw new ArgumentException("Invalid EVM log continuation token.");
        var parts = value.Split(':');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var block) ||
            !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            throw new ArgumentException("Invalid EVM log continuation token.");
        return (block, index);
    }

    internal static string ReadHash(JsonElement value)
    {
        var hash = value.GetString();
        if (!ValidHex(hash, 64))
            throw new InvalidDataException("The node returned an invalid EVM hash.");
        return hash!.ToLowerInvariant();
    }

    internal static long ReadQuantity(JsonElement value)
    {
        var raw = value.GetString();
        if (raw is not { Length: >= 3 and <= 18 } || !raw.StartsWith("0x", StringComparison.Ordinal) ||
            !long.TryParse(raw.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var parsed) || parsed < 0)
            throw new InvalidDataException("The node returned an invalid EVM quantity.");
        return parsed;
    }

    internal static string Quantity(long value) => "0x" + value.ToString("x", CultureInfo.InvariantCulture);

    private static bool ValidHex(string? value, int digits) => value is not null && value.Length == digits + 2 &&
        value.StartsWith("0x", StringComparison.Ordinal) && value.Skip(2).All(Uri.IsHexDigit);

    private EvmSettings CaptureSettings(NativeConnection? connection)
    {
        var settings = EvmSettings.Capture(connection, NativeDataProviderType is ProviderType.ImmutableZkEVMOASIS or ProviderType.RootstockOASIS);
        var matchesProvider = NativeDataProviderType switch
        {
            ProviderType.OptimismOASIS => settings.Chain is 10 or 11155420,
            ProviderType.BaseOASIS => settings.Chain is 8453 or 84532,
            ProviderType.ScrollOASIS => settings.Chain == 534352,
            ProviderType.ArbitrumOASIS => settings.Chain is 42161 or 42170 or 421614,
            ProviderType.AvalancheOASIS => settings.Chain is 43114 or 43113,
            ProviderType.MonadOASIS => settings.Chain is 143 or 10143,
            ProviderType.RoninOASIS => settings.Chain is 2020 or 202601,
            ProviderType.RootstockOASIS => settings.Chain is 30 or 31,
            ProviderType.LensOASIS => settings.Chain == 232 && settings.Contract == "0xcb5e109ffc0e15565082d78e68dddf2573703580",
            ProviderType.LensV2OASIS => settings.Chain == 137 && settings.Contract == "0xdb46d1dc155634fbc732f92e853b10b288ad5a1d",
            ProviderType.SafeOASIS => settings.Chain == 1 && settings.Contract is SafeFactoryV130 or SafeFactoryV141,
            ProviderType.CargoOASIS => settings.Chain == 1 && settings.Contract == CargoGems,
            ProviderType.EigenLayerOASIS => settings.Chain == 1 && settings.Contract == "0x39053d51b77dc0d36036fc1fcc8cb819df8ef37a",
            ProviderType.StoryProtocolOASIS => settings.Chain == 1514,
            ProviderType.ImmutableZkEVMOASIS => settings.Chain is 13371 or 13473,
            ProviderType.FantomOASIS => settings.Chain == 250,
            ProviderType.AbstractOASIS => settings.Chain is 2741 or 11124,
            ProviderType.BerachainOASIS => settings.Chain is 80094 or 80069,
            ProviderType.SeiOASIS => settings.Chain is 1329 or 1328,
            ProviderType.ZkSyncOASIS => settings.Chain is 324 or 312,
            ProviderType.BNBChainOASIS => settings.Chain is 56 or 97,
            ProviderType.BasechainOASIS => settings.Chain is 8453 or 84532,
            ProviderType.LineaOASIS => settings.Chain is 59144 or 59141,
            ProviderType.PolygonOASIS => settings.Chain is 137 or 80002,
            _ => true
        };
        if (!matchesProvider)
            throw new NativeConnectionRefusedException(NativeDataProviderType == ProviderType.CargoOASIS
                ? "Supply the original Cargo Gems contract on Ethereum mainnet."
                : "The supplied EVM chain ID is outside the selected provider's supported networks.");
        return settings;
    }

    private sealed record EvmSettings(Uri Endpoint, long Chain, string Contract, long From, long To, string? BlockHash)
    {
        internal static EvmSettings Capture(NativeConnection? connection, bool requireBlockHash)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Send the RPC endpoint, chain ID, contract and finalized block range.");
            if (requireBlockHash)
                connection.RequireOnly("rpcUrl", "chainId", "contract", "fromBlock", "toBlock", "blockHash");
            else
                connection.RequireOnly("rpcUrl", "chainId", "contract", "fromBlock", "toBlock");
            if (!Uri.TryCreate(connection.Require("rpcUrl"), UriKind.Absolute, out var endpoint) ||
                (endpoint.Scheme != Uri.UriSchemeHttps &&
                 !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)) ||
                endpoint.UserInfo.Length > 0 || endpoint.Fragment.Length > 0)
                throw new NativeConnectionRefusedException("Supply an HTTPS JSON-RPC endpoint.");

            var contract = connection.Require("contract");
            if (!ValidHex(contract, 40))
                throw new NativeConnectionRefusedException("Supply one contract as a 20-byte hexadecimal address.");
            if (!long.TryParse(connection.Require("chainId"), NumberStyles.None, CultureInfo.InvariantCulture, out var chain) || chain < 1 ||
                !long.TryParse(connection.Require("fromBlock"), NumberStyles.None, CultureInfo.InvariantCulture, out var from) ||
                !long.TryParse(connection.Require("toBlock"), NumberStyles.None, CultureInfo.InvariantCulture, out var to) ||
                to < from || to - from >= MaximumBlocks)
                throw new NativeConnectionRefusedException("Supply a positive decimal chain ID and a finalized range of up to 128 blocks.");
            var blockHash = requireBlockHash ? connection.Require("blockHash") : null;
            if (requireBlockHash && (from != to || !ValidHex(blockHash, 64)))
                throw new NativeConnectionRefusedException("Supply one block height and its 32-byte block hash.");
            return new EvmSettings(endpoint, chain, contract.ToLowerInvariant(), from, to, blockHash?.ToLowerInvariant());
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
