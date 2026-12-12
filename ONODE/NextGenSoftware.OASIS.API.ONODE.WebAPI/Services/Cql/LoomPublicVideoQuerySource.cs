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

public sealed class LoomPublicVideoQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string VideoOrigin = "https://www.loom.com/";
    private static readonly string[] OfficialVideoIds = [
        "e5b8c04bca094dd8a5507925ab887002",
        "ac83b286cb134d578fb23d039a335df2",
        "7cf41d602121457ab94411c68f12164f"
    ];
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 64 * 1024,
        Timeout = TimeSpan.FromSeconds(10)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, string> videos;

    public LoomPublicVideoQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The Loom public video source requires three distinct teaching identities.");
        this.owner = owner;
        videos = catalogue.Zip(OfficialVideoIds).ToDictionary(pair => pair.First, pair => pair.Second);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact public Atlassian Loom video metadata read from the official oEmbed API.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, videos.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken token)
    {
        var id = videos[key];
        var shareUrl = VideoOrigin + "share/" + id;
        using var response = await client.GetAsync(VideoOrigin + "v1/oembed?url=" + Uri.EscapeDataString(shareUrl), token);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
        var result = document.RootElement;
        var html = result.GetProperty("html").GetString();
        var title = result.GetProperty("title").GetString();
        var width = result.GetProperty("width").GetInt32();
        var height = result.GetProperty("height").GetInt32();
        var embedUrl = VideoOrigin + "embed/" + id;
        if (result.GetProperty("type").GetString() != "video" || result.GetProperty("provider_name").GetString() != "Loom" ||
            result.GetProperty("version").GetString() != "1.0" || result.GetProperty("provider_url").GetString() != "https://www.loom.com" ||
            title is not { Length: > 0 and <= 250 } || title.Any(char.IsControl) || width is < 1 or > 10000 || height is < 1 or > 10000 ||
            html is not { Length: > 0 and <= 8192 } || !html.Contains("src=" + '"' + embedUrl + '"', StringComparison.Ordinal))
            throw new InvalidDataException("Loom oEmbed returned an unexpected teaching video.");

        var holon = new Holon { Id = key, Name = title, CreatedByAvatarId = owner, IsPublic = true, IsActive = true };
        holon.ProviderUniqueStorageKey[QueryProviderType] = id;
        holon.MetaData["LoomVideoId"] = id;
        holon.MetaData["LoomVideoWidth"] = width;
        holon.MetaData["LoomVideoHeight"] = height;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(videos.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.LoomOASIS;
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
