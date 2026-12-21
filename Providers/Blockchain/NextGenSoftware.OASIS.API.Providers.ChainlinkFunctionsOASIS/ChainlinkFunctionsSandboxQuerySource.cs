using System;
using System.Collections.Generic;
using System.Linq;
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
    private readonly FunctionsRouterReadClient reader = new();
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

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var subscription = await reader.ReadAsync(subscriptions[key], cancellationToken);
        if (subscription is null) return null!;
        var subscriptionId = subscription.Id;
        var holon = new Holon
        {
            Id = key, Name = "Chainlink Functions subscription " + subscriptionId,
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = subscriptionId;
        holon.MetaData["ChainlinkFunctionsSubscriptionId"] = subscriptionId;
        holon.MetaData["ChainlinkFunctionsRouter"] = ChainlinkFunctionsOASIS.MainnetRouter;
        holon.MetaData["ChainlinkFunctionsFinalizedBlock"] = subscription.FinalizedBlockHash;
        holon.MetaData["ChainlinkFunctionsConsumerCount"] = subscription.ConsumerCount;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            await reader.VerifyChainAsync(cancellationToken);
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
    public void Dispose() { IsProviderActivated = false; reader.Dispose(); }
}
