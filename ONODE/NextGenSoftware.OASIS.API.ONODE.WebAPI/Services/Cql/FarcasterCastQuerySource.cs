using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.FarcasterOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class FarcasterCastQuerySource : OASISProvider, ICosmicQueryStorageProvider, ICosmicReadOnlyQueryActivation
{
    private const string Endpoint = "https://haatz.quilibrium.com/";
    private const long Fid = 3;
    private static readonly IReadOnlyDictionary<Guid, (string Hash, long Timestamp)> Catalogue =
        new Dictionary<Guid, (string, long)>
        {
            [Guid.Parse("950781f5-e58c-3b78-b991-967923770646")] = ("0x950781f5e58c3b78b991967923770646a58d6f1b", 60212418),
            [Guid.Parse("bae283c3-b38b-9651-3e17-dd728b2e5407")] = ("0xbae283c3b38b96513e17dd728b2e5407f95f9ee6", 60213339),
            [Guid.Parse("07c60594-cf75-9934-ae6e-13d66227aafa")] = ("0x07c60594cf759934ae6e13d66227aafa1102a1eb", 60226317)
        };
    private static readonly Guid Probe = Guid.Parse("950781f5-e58c-3b78-b991-967923770646");
    private readonly SnapchainNativeCastReader reader = new();
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;

    internal FarcasterCastQuerySource(Guid owner)
    {
        if (owner == Guid.Empty)
            throw new ArgumentException("The reviewed Snapchain cast source requires a projection owner.");
        this.owner = owner;
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact public cast metadata by author and hash from Farcaster Snapchain.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 1, Catalogue.Keys.ToHashSet());
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.FarcasterOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(Probe, cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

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

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Catalogue.TryGetValue(id, out var cast))
            throw new InvalidDataException("The requested identity is outside the reviewed Farcaster cast catalogue.");
        var connection = new NativeConnection
        {
            ["endpoint"] = Endpoint,
            ["fid"] = Fid.ToString(CultureInfo.InvariantCulture),
            ["castHashes"] = cast.Hash
        };
        var result = await reader.QueryNativeRecordsAsync("casts", "castHash", cast.Hash,
            ["fid", "castHash", "timestampFarcasterSeconds", "mentionCount"], 1, connection, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsError || result.IsWarning || result.Result is not { Count: 1 } records)
            throw new InvalidDataException("Snapchain did not return the exact reviewed cast.", result.Exception);

        var record = records[0];
        if (record.NativeKey != Fid.ToString(CultureInfo.InvariantCulture) + ":" + cast.Hash ||
            record.Fields["fid"] is not long fid || fid != Fid ||
            record.Fields["castHash"] is not string hash || hash != cast.Hash ||
            record.Fields["timestampFarcasterSeconds"] is not long timestamp || timestamp != cast.Timestamp ||
            record.Fields["mentionCount"] is not long mentions || mentions < 0)
            throw new InvalidDataException("Snapchain returned data outside the exact Farcaster cast identity.");
        return JsonSerializer.Serialize(new
        {
            id, createdByAvatarId = owner, isPublic = true, holonType = 0,
            name = "Farcaster cast " + hash[..12],
            metaData = new Dictionary<string, object>
            {
                ["FarcasterFid"] = fid,
                ["FarcasterCastHash"] = hash,
                ["FarcasterTimestampSeconds"] = timestamp,
                ["FarcasterMentionCount"] = mentions
            }
        });
    }
}
