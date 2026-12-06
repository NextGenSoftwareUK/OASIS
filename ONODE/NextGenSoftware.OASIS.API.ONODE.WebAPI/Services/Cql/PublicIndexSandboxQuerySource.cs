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

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public sealed class PublicIndexSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string GoldskyEndpoint = "https://api.goldsky.com/api/public/project_clz85cxrvng3n01ughcv5e7hg/subgraphs/uniswap-v3-taiko/mainnet/gn";
    private const string GoldskyDeployment = "QmZqa131eFDGWaiv6Hoo1sNEsoviQaqDApZcWmcHUd3PRs";
    private const int GoldskyHeight = 14946939;
    private const string AlgoliaEndpoint = "https://latency-dsn.algolia.net/1/indexes/instant_search/";
    // Algolia publishes this search-only credential in its InstantSearch demo source.
    private const string AlgoliaDemoSearchKey = "6be0576ff61c053d5f9a3225e2a90f76";
    private static readonly string[] GoldskyPoolIds = ["0x1dd9760d837a6d4a00180bd6e00992dc48f42d75", "0x3b96fba3c099028ef083e68e682bdd9c0c2ce344", "0x5dfa952a395cd24df6ee4461b294ef0188a1a52f"];
    private static readonly string[] AlgoliaProductIds = ["5477500", "4397400", "5588602"];

    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, string> catalogue;

    public PublicIndexSandboxQuerySource(ProviderType provider, Guid owner, IReadOnlyList<Guid> keys)
    {
        var nativeIds = provider switch
        {
            global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.GoldskyOASIS => GoldskyPoolIds,
            global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.AlgoliaOASIS => AlgoliaProductIds,
            _ => throw new ArgumentOutOfRangeException(nameof(provider))
        };
        if (owner == Guid.Empty || keys is not { Count: 3 } || keys.Any(id => id == Guid.Empty) ||
            keys.Distinct().Count() != keys.Count)
            throw new ArgumentException("The public index reader requires three distinct teaching identities.");
        this.owner = owner;
        QueryProviderType = provider;
        catalogue = keys.Zip(nativeIds).ToDictionary(pair => pair.First, pair => pair.Second);
        ProviderType = new EnumValue<ProviderType>(provider);
        ProviderName = provider.ToString();
        ProviderDescription = "Exact point reads from an officially published native index.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(provider, ReadAsync, 3, catalogue.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var nativeId = catalogue[key];
        var holon = new Holon { Id = key, CreatedByAvatarId = owner, IsPublic = true, IsActive = true };
        holon.ProviderUniqueStorageKey[QueryProviderType] = nativeId;
        if (QueryProviderType == global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.GoldskyOASIS)
            await ReadGoldskyAsync(holon, nativeId, cancellationToken);
        else
            await ReadAlgoliaAsync(holon, nativeId, cancellationToken);
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    private async Task ReadGoldskyAsync(Holon holon, string nativeId, CancellationToken cancellationToken)
    {
        const string selection = "query TeachingPool($id: ID!, $height: Int!) { " +
            "_meta(block:{number:$height}) { deployment hasIndexingErrors block { number } } " +
            "pool(id:$id, block:{number:$height}) { id feeTier } }";
        using var response = await client.PostAsJsonAsync(GoldskyEndpoint,
            new { query = selection, variables = new { id = nativeId, height = GoldskyHeight } }, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var root = document.RootElement;
        var data = root.GetProperty("data");
        var metadata = data.GetProperty("_meta");
        var pool = data.GetProperty("pool");
        var fee = pool.GetProperty("feeTier").GetString();
        if (root.TryGetProperty("errors", out _) || metadata.GetProperty("deployment").GetString() != GoldskyDeployment ||
            metadata.GetProperty("hasIndexingErrors").GetBoolean() ||
            metadata.GetProperty("block").GetProperty("number").GetInt32() != GoldskyHeight ||
            pool.GetProperty("id").GetString() != nativeId || fee is not ("3000" or "10000"))
            throw new InvalidDataException("The Goldsky result differs from the reviewed Taiko pool catalogue.");
        holon.Name = "Taiko indexed liquidity pool " + nativeId;
        holon.MetaData["GoldskyIndexedBlock"] = GoldskyHeight;
        holon.MetaData["GoldskyPoolFeeTier"] = fee;
    }

    private async Task ReadAlgoliaAsync(Holon holon, string nativeId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AlgoliaEndpoint + nativeId + "?attributesToRetrieve=objectID%2Cname");
        request.Headers.Add("X-Algolia-Application-Id", "latency");
        request.Headers.Add("X-Algolia-API-Key", AlgoliaDemoSearchKey);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var item = document.RootElement;
        var name = item.GetProperty("name").GetString();
        if (item.GetProperty("objectID").GetString() != nativeId || name is not { Length: > 0 and <= 256 })
            throw new InvalidDataException("The Algolia result differs from the reviewed demo index catalogue.");
        holon.Name = name;
        holon.MetaData["AlgoliaIndexName"] = "instant_search";
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(catalogue.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType { get; }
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
