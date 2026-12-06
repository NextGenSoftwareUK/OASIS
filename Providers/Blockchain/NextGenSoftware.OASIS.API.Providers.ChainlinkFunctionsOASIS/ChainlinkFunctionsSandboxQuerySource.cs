using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS;

public sealed class ChainlinkFunctionsSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string Endpoint = "https://ethereum-rpc.publicnode.com/";
    // The reviewed endpoint serves Ethereum from block 15,500,000. Bind its
    // identity with a fixed historical block it can supply and the chain ID.
    private const string CheckpointHeight = "0x1036640";
    private const string CheckpointHash = "0x96cfa0fb5e50b0a3f6cc76f3299cfbf48f17e8b41798d1394474e67ec8a97e9f";
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, ulong> subscriptions;

    public ChainlinkFunctionsSandboxQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The Functions Router source requires exactly three teaching identities.");
        this.owner = owner;
        subscriptions = catalogue.Select((key, index) => (key, id: (ulong)index + 1))
            .ToDictionary(x => x.key, x => x.id);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Public finalized subscription metadata from the Ethereum Chainlink Functions Router.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, subscriptions.Keys.ToHashSet());
    }

    private async Task<JsonElement> RpcAsync(string method, object[] parameters, CancellationToken token)
    {
        using var content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters });
        using var response = await client.PostAsync(Endpoint, content, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
        var root = document.RootElement;
        if (root.GetProperty("jsonrpc").GetString() != "2.0" || root.GetProperty("id").GetInt32() != 1 ||
            root.TryGetProperty("error", out _))
            throw new InvalidDataException("The Functions Router RPC envelope differs from the expected response.");
        return root.GetProperty("result").Clone();
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var head = await RpcAsync("eth_getBlockByNumber", new object[] { "finalized", false }, cancellationToken);
        var hash = head.GetProperty("hash").GetString();
        if (hash is not { Length: 66 } || !hash.StartsWith("0x", StringComparison.Ordinal) ||
            hash[2..].Any(character => !char.IsAsciiHexDigitLower(character)))
            throw new InvalidDataException("The Functions Router read requires a finalized block hash.");
        var id = subscriptions[key];
        var data = ChainlinkFunctionsOASIS.GetSubscriptionSelector + id.ToString("x64");
        var result = await RpcAsync("eth_call", new object[] {
            new { to = ChainlinkFunctionsOASIS.MainnetRouter.ToLowerInvariant(), data },
            new { blockHash = hash, requireCanonical = true } }, cancellationToken);
        var encoded = result.GetString();
        if (encoded is not { Length: > 2 and <= 65538 } || !encoded.StartsWith("0x", StringComparison.Ordinal) ||
            (encoded.Length - 2) % 64 != 0)
            throw new InvalidDataException("The Functions Router returned an invalid ABI reply.");
        var subscriptionId = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var subscription = ChainlinkFunctionsOASIS.Decode(subscriptionId, encoded[2..]);
        if (subscription.Owner == "0x0000000000000000000000000000000000000000") return null!;
        var holon = new Holon
        {
            Id = key, Name = "Chainlink Functions subscription " + subscriptionId,
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = subscriptionId;
        holon.MetaData["ChainlinkFunctionsSubscriptionId"] = subscriptionId;
        holon.MetaData["ChainlinkFunctionsRouter"] = ChainlinkFunctionsOASIS.MainnetRouter;
        holon.MetaData["ChainlinkFunctionsFinalizedBlock"] = hash;
        holon.MetaData["ChainlinkFunctionsConsumerCount"] = subscription.Consumers.Count;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            var chain = await RpcAsync("eth_chainId", Array.Empty<object>(), cancellationToken);
            var checkpoint = await RpcAsync("eth_getBlockByNumber", new object[] { CheckpointHeight, false }, cancellationToken);
            if (chain.GetString() != "0x1" || checkpoint.GetProperty("number").GetString() != CheckpointHeight ||
                checkpoint.GetProperty("hash").GetString() != CheckpointHash)
                throw new InvalidDataException("The Ethereum chain identity differs from the reviewed Functions Router source.");
            var probe = await query.VerifyProbeAsync(subscriptions.Keys.First(), cancellationToken);
            IsProviderActivated = !probe.IsError && probe.Result;
            return probe;
        }
        catch (Exception error)
        {
            return new(false) { IsError = true, Exception = error,
                ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE" };
        }
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.ChainlinkFunctionsOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon => query.AdmitsPublicIdentityLookup(plan);
    public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync(default);
    public override OASISResult<bool> DeActivateProvider()
    {
        IsProviderActivated = false;
        return new(true);
    }
    public override Task<OASISResult<bool>> DeActivateProviderAsync() => Task.FromResult(DeActivateProvider());
    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon =>
        query.ExecuteAsync(plan, maximumResults, IsProviderActivated, false, cancellationToken);
    public void Dispose() { IsProviderActivated = false; client.Dispose(); }
}
