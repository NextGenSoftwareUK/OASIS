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

public sealed class AzureBlobPublicMetadataQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string BucketOrigin = "https://azureopendatastorage.blob.core.windows.net/isdweatherdatacontainer/";
    private sealed record PublishedObject(string Key, long Length, string ETag, string Name);
    private static readonly PublishedObject[] PublishedObjects = [
        new("ISDWeather/year=2010/month=1/part-00000-tid-2290325230489211638-1916fc07-7021-40f6-a878-3bedfdbd96f0-2417-1.c000.snappy.parquet", 18784885, "\"0x8D8093A740C3AAD\"", "NOAA ISD weather January 2010 partition 1"),
        new("ISDWeather/year=2010/month=1/part-00001-tid-2290325230489211638-1916fc07-7021-40f6-a878-3bedfdbd96f0-2413-1.c000.snappy.parquet", 19580234, "\"0x8D80938CB899447\"", "NOAA ISD weather January 2010 partition 2"),
        new("ISDWeather/year=2010/month=1/part-00002-tid-2290325230489211638-1916fc07-7021-40f6-a878-3bedfdbd96f0-2412-1.c000.snappy.parquet", 19511439, "\"0x8D80938CADCAFBC\"", "NOAA ISD weather January 2010 partition 3")
    ];
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        Timeout = TimeSpan.FromSeconds(8)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, PublishedObject> objects;

    public AzureBlobPublicMetadataQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The public Azure Blob source requires three exact teaching identities.");
        this.owner = owner;
        objects = catalogue.Zip(PublishedObjects).ToDictionary(pair => pair.First, pair => pair.Second);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact native HEAD metadata from three Microsoft Azure Open Datasets weather objects.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, objects.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken token)
    {
        var expected = objects[key];
        using var request = new HttpRequestMessage(HttpMethod.Head, BucketOrigin + expected.Key);
        request.Headers.Add("x-ms-version", "2021-12-02");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength != expected.Length || response.Headers.ETag?.Tag != expected.ETag ||
            !response.Headers.Contains("x-ms-request-id") ||
            !response.Headers.TryGetValues("x-ms-blob-type", out var types) || types.SingleOrDefault() != "BlockBlob")
            throw new InvalidDataException("Native Azure Blob metadata differs from the exact published object.");
        var holon = new Holon { Id = key, Name = expected.Name, CreatedByAvatarId = owner, IsPublic = true, IsActive = true };
        holon.ProviderUniqueStorageKey[QueryProviderType] = expected.Key;
        holon.MetaData["AzureBlobKey"] = expected.Key;
        holon.MetaData["AzureBlobLength"] = expected.Length;
        holon.MetaData["AzureBlobETag"] = expected.ETag;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(objects.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.AzureStorageOASIS;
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
