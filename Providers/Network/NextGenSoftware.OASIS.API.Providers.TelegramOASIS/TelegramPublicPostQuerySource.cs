using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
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

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS;

public sealed class TelegramPublicPostQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    // Telegram’s official post widget exposes the exact identity of an anonymous public post.
    private const string Channel = "telegram";
    private static readonly ulong[] PostIds = [460, 459, 458];
    private static readonly Regex PublishedTime = new(
        """<time\b[^<>]{0,300}\bdatetime="([^"]{20,32})"[^<>]{0,100}>""",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, ulong> posts;

    public TelegramPublicPostQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The Telegram public-post source requires exactly three teaching identities.");
        this.owner = owner;
        posts = catalogue.Select((key, index) => (key, id: PostIds[index]))
            .ToDictionary(x => x.key, x => x.id);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "The official Telegram channel’s public post metadata.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, posts.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var id = posts[key].ToString(CultureInfo.InvariantCulture);
        var record = await ReadNativePostAsync(client, Channel, id, cancellationToken);
        var holon = new Holon
        {
            Id = key, Name = "Telegram public post " + id,
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = record.NativeKey;
        foreach (var field in record.Fields.Where(field => field.Key != "name"))
            holon.MetaData[field.Key] = field.Value;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    internal const string Source = "telegram-public-post";
    internal const string Origin = "https://t.me/";

    internal static async Task<NativeRecord> ReadNativePostAsync(HttpClient client, string channel, string id, CancellationToken cancellationToken)
    {
        var postIdentity = channel + "/" + id;
        var postUrl = Origin + postIdentity;
        using var response = await client.GetAsync(postUrl + "?embed=1&mode=tme", cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType != "text/html")
            throw new InvalidDataException("The native Telegram response is not an official post widget.");
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        var when = PublishedTime.Matches(html);
        if (!html.Contains($"data-post=\"{postIdentity}\"", StringComparison.Ordinal) ||
            when.Count != 1 || !DateTimeOffset.TryParseExact(when[0].Groups[1].Value, "yyyy-MM-dd'T'HH:mm:sszzz",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var published))
            throw new InvalidDataException("The Telegram post widget returned a different identity or missing timestamp.");
        return new NativeRecord(Source, postIdentity, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = "Telegram public post " + id,
            ["TelegramPublicChannel"] = channel,
            ["TelegramPublicPostId"] = id,
            ["TelegramPublicPostUrl"] = postUrl,
            ["TelegramPublicPostPublishedUtc"] = published.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
        });
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(posts.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.TelegramOASIS;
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
