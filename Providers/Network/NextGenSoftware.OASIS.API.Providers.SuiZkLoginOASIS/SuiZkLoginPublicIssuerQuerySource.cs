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

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS;

public sealed class SuiZkLoginPublicIssuerQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private readonly SuiZkLoginAuthenticatorReader reader = new();
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, string> issuers;

    public SuiZkLoginPublicIssuerQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The Sui zkLogin source requires exactly three teaching identities.");
        this.owner = owner;
        issuers = catalogue.Select((key, index) => (key, id: SuiZkLoginAuthenticatorReader.Issuers[index]))
            .ToDictionary(x => x.key, x => x.id);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Public zkLogin issuer metadata from the native Sui authenticator state.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, issuers.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var issuer = issuers[key];
        var observation = (await reader.ReadAsync([issuer], cancellationToken)).Single();
        if (observation.ActiveKeyCount == 0) return null!;
        var holon = new Holon
        {
            Id = key, Name = "Sui zkLogin issuer " + issuer,
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = issuer;
        holon.MetaData["SuiZkLoginIssuer"] = issuer;
        holon.MetaData["SuiZkLoginActiveKeyCount"] = observation.ActiveKeyCount;
        holon.MetaData["SuiZkLoginMostRecentKeyEpoch"] = observation.MostRecentKeyEpoch;
        holon.MetaData["SuiZkLoginAuthenticatorDigest"] = observation.Digest;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(issuers.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.SuiZkLoginOASIS;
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
