using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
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

namespace NextGenSoftware.OASIS.API.Providers.AlchemyOASIS;

public sealed class AlchemyPublicNftQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    // Alchemy documents this demo route in its NFT API quickstart.
    private const string Endpoint = "https://eth-mainnet.g.alchemy.com/nft/v3/demo/getNFTMetadata";
    private const string Contract = "0xe785e82358879f061bc3dcac6f0444462d4b5330";
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, ulong> tokens;

    public AlchemyPublicNftQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The Alchemy NFT source requires exactly three teaching identities.");
        this.owner = owner;
        tokens = catalogue.Select((key, index) => (key, id: (ulong)index + 44))
            .ToDictionary(x => x.key, x => x.id);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Public ERC-721 metadata from the official Alchemy NFT API.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, tokens.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var tokenId = tokens[key].ToString(CultureInfo.InvariantCulture);
        var uri = $"{Endpoint}?contractAddress={Contract}&tokenId={tokenId}&tokenType=ERC721&refreshCache=false&tokenUriTimeoutInMs=1";
        using var response = await client.GetAsync(uri, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var token = document.RootElement;
        var contract = token.GetProperty("contract");
        if (token.GetProperty("tokenId").GetString() != tokenId || token.GetProperty("tokenType").GetString() != "ERC721" ||
            !string.Equals(contract.GetProperty("address").GetString(), Contract, StringComparison.OrdinalIgnoreCase) ||
            contract.GetProperty("symbol").GetString() != "WOW")
            throw new InvalidDataException("The Alchemy NFT API returned a token outside the reviewed catalogue.");
        var holon = new Holon
        {
            Id = key, Name = "World of Women token " + tokenId,
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = Contract + ":" + tokenId;
        holon.MetaData["AlchemyNftContractAddress"] = Contract;
        holon.MetaData["AlchemyNftTokenId"] = tokenId;
        holon.MetaData["AlchemyNftTokenType"] = "ERC721";
        holon.MetaData["AlchemyNftSymbol"] = "WOW";
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(tokens.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.AlchemyOASIS;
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
