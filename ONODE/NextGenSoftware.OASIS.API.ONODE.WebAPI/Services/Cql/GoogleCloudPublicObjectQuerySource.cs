using System;
using System.Collections.Generic;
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

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public sealed class GoogleCloudPublicObjectQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string Bucket = "gcp-public-data-landsat";
    private const string ObjectApi = "https://storage.googleapis.com/storage/v1/b/" + Bucket + "/o/";
    private const string Scene = "LC08/01/001/002/LC08_L1GT_001002_20160817_20170322_01_T2/LC08_L1GT_001002_20160817_20170322_01_T2_";
    private sealed record PublishedObject(string Name, string Generation, string Size, string Crc32C);
    private static readonly PublishedObject[] PublishedObjects = [
        new("ANG.txt", "1502391044760665", "117255", "PYTqRQ=="),
        new("B1.TIF", "1502391058568908", "75085385", "O77zAQ=="),
        new("B10.TIF", "1502391069301522", "40612836", "Rym+1A==")
    ];
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 16 * 1024,
        Timeout = TimeSpan.FromSeconds(8)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, PublishedObject> objects;

    public GoogleCloudPublicObjectQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The public Google Cloud Storage source requires three exact teaching identities.");
        this.owner = owner;
        objects = catalogue.Zip(PublishedObjects).ToDictionary(pair => pair.First, pair => pair.Second);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact Google Cloud Storage metadata from three fixed public Landsat object generations.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, objects.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken token)
    {
        var expected = objects[key];
        var objectName = Scene + expected.Name;
        var requestUri = ObjectApi + Uri.EscapeDataString(objectName) + "?generation=" + expected.Generation +
            "&fields=bucket,name,generation,metageneration,size,crc32c";
        using var response = await client.GetAsync(requestUri, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var metadata = document.RootElement;
        if (metadata.GetProperty("bucket").GetString() != Bucket || metadata.GetProperty("name").GetString() != objectName ||
            metadata.GetProperty("generation").GetString() != expected.Generation ||
            metadata.GetProperty("metageneration").GetString() != "1" ||
            metadata.GetProperty("size").GetString() != expected.Size || metadata.GetProperty("crc32c").GetString() != expected.Crc32C)
            throw new InvalidDataException("Native Google Cloud Storage metadata differs from the reviewed object generation.");

        var holon = new Holon { Id = key, Name = "Landsat 8 " + expected.Name, CreatedByAvatarId = owner, IsPublic = true, IsActive = true };
        holon.ProviderUniqueStorageKey[QueryProviderType] = objectName;
        holon.MetaData["GoogleCloudBucket"] = Bucket;
        holon.MetaData["GoogleCloudObjectGeneration"] = expected.Generation;
        holon.MetaData["GoogleCloudObjectSize"] = expected.Size;
        holon.MetaData["GoogleCloudObjectCrc32C"] = expected.Crc32C;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(objects.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.GoogleCloudOASIS;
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
