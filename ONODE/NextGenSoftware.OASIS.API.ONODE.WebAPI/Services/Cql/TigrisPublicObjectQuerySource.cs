using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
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

public sealed class TigrisPublicObjectQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string BucketOrigin = "https://small-sky-6309.fly.storage.tigris.dev/";
    private sealed record PublishedObject(string Key, long Length, string ETag, string Name);
    private static readonly PublishedObject[] PublishedObjects = [
        new("98c02ac7-28e5-45f2-ab9c-13b747fe93b6-IpsBrasil2024_RelMetodo_PT_web.pdf", 6474912, "\"f1318a2b367f28be0328af5f20846ac5\"", "IPS Brasil 2024 methodology"),
        new("reports/0d564152-e1ca-4463-88a6-d68fb702b368/IpsBrasil2025_RExec_PT_DIGITAL_28jun2025.pdf", 21776457, "\"98a4f4b0f5a6b7fea66d2a82f42fe152\"", "IPS Brasil 2025 executive report"),
        new("6a60403e-6aa0-476e-a5f9-eac5bb7f0d10-IpsBrasil2024_EN_final%20-%20ajustado2.pdf", 14759772, "\"eb0113e4252501d42a1440bebed73bce\"", "IPS Brasil 2024 English report")
    ];
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        Timeout = TimeSpan.FromSeconds(8)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, PublishedObject> objects;

    public TigrisPublicObjectQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The public Tigris source requires three exact teaching identities.");
        this.owner = owner;
        objects = catalogue.Zip(PublishedObjects).ToDictionary(pair => pair.First, pair => pair.Second);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact native HEAD metadata from three publisher-linked Tigris objects.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, objects.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken token)
    {
        var expected = objects[key];
        using var request = new HttpRequestMessage(HttpMethod.Head, BucketOrigin + expected.Key);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType != "application/pdf" ||
            response.Content.Headers.ContentLength != expected.Length || response.Headers.ETag?.Tag != expected.ETag ||
            !response.Headers.Contains("x-amz-request-id") || !response.Headers.Contains("x-tigris-read-source"))
            throw new InvalidDataException("Native Tigris metadata differs from the exact published object.");
        var holon = new Holon { Id = key, Name = expected.Name, CreatedByAvatarId = owner, IsPublic = true, IsActive = true };
        holon.ProviderUniqueStorageKey[QueryProviderType] = expected.Key;
        holon.MetaData["TigrisObjectKey"] = expected.Key;
        holon.MetaData["TigrisObjectLength"] = expected.Length;
        holon.MetaData["TigrisObjectETag"] = expected.ETag;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(objects.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.TigrisOASIS;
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
