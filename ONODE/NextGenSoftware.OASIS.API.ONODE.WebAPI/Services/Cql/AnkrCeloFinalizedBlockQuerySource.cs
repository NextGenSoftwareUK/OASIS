#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class AnkrCeloFinalizedBlockQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation
{
    private const string Source = "ankr-celo-finalized-blocks";
    private const string FirstHash = "0xe62a27faead1b293986fea1263f3a173136ae45f052917ada437172f961cb681";
    private const string SecondHash = "0x910063e1efb9c2a1f2cec2001ec0d6bcd74c1e266a1861ba492fbf64d6540d6b";
    private static readonly Dictionary<Guid, BlockIdentity> Catalogue = new BlockIdentity[]
    {
        new(85000000, FirstHash, null),
        new(85000001, SecondHash, FirstHash),
        new(85000002, null, SecondHash)
    }.ToDictionary(row => LogicalId(row.Height));

    private readonly Guid owner;
    private readonly EvmNativeBlockMetadataReader reader = new(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.AnkrOASIS);
    private readonly BoundedPublicKeyValueQuery query;

    internal AnkrCeloFinalizedBlockQuerySource(Guid owner)
    {
        if (owner == Guid.Empty) throw new ArgumentException("The reviewed Ankr catalogue requires a projection owner.");
        this.owner = owner;
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Reviewed public Celo finalized block metadata read through Ankr.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, Catalogue.Count, Catalogue.Keys.ToHashSet());
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.AnkrOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;

    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(LogicalId(85000000), cancellationToken);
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
        if (!Catalogue.TryGetValue(id, out var expected))
            throw new InvalidDataException("The selected holon is outside the reviewed Ankr block catalogue.");

        var height = expected.Height.ToString(CultureInfo.InvariantCulture);
        var result = await reader.ReadNativeRecordsAsync(Source, null, 1,
            new NativeConnection { ["heights"] = height }, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsError || result.Result?.Records.SingleOrDefault() is not { } row || row.NativeKey != height ||
            (expected.Hash != null && !Equals(row.Fields["CeloBlockHash"], expected.Hash)) ||
            (expected.ParentHash != null && !Equals(row.Fields["CeloParentHash"], expected.ParentHash)))
            throw new InvalidDataException("Ankr did not return the reviewed finalized Celo block.");

        return JsonSerializer.Serialize(new
        {
            id, createdByAvatarId = owner, isPublic = true, holonType = 0,
            name = "Celo block " + height,
            description = "Finalized Celo block metadata read through Ankr",
            metaData = row.Fields.Where(field => field.Key != "name").ToDictionary(field => field.Key, field => field.Value)
        });
    }

    private static Guid LogicalId(long height) =>
        Guid.ParseExact(Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Source + ":" + height.ToString(CultureInfo.InvariantCulture))).AsSpan(0, 16)), "N");

    private sealed record BlockIdentity(long Height, string? Hash, string? ParentHash);
}
