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
using NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS;
using NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class ReviewedNativeCatalogueQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation
{
    private readonly string source;
    private readonly int expectedNativeRows;
    private readonly string recordLabel;
    private readonly Guid owner;
    private readonly NativeConnection connection;
    private readonly INativeDataImportProvider reader;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Dictionary<string, Guid> identities;
    private readonly SemaphoreSlim activationGate = new(1, 1);
    private volatile IReadOnlyDictionary<Guid, string>? verified;
    /// <summary>Why this host cannot read the source at all, for example a missing API key.</summary>
    private string? unavailable;

    internal static ReviewedNativeCatalogueQuerySource ZkSyncOs(string configuration)
    {
        using var document = ParseConfiguration(configuration);
        var root = document.RootElement;
        var owner = ProjectionOwner(root, 5);
        var modules = ThreeRecords(root, "modules");
        var chainId = root.GetProperty("chainId").GetString()!;
        var genesis = root.GetProperty("genesisHash").GetString()!;
        var connection = new NativeConnection
        {
            ["rpcUrl"] = root.GetProperty("rpcUrl").GetString()!,
            ["chainId"] = chainId,
            ["genesisHash"] = genesis,
            ["modules"] = modules.GetRawText()
        };
        return new(new ZkSyncSsoNativeValidatorReader(), "zksync-sso-finalized-validators", owner, connection,
            modules.EnumerateArray().Select(module => module.GetProperty("address").GetString()!),
            "ZKsync OS validator", "Reviewed finalized ZKsync OS validator metadata.",
            $"zksync-sso-finalized-validators:{chainId}:{genesis}");
    }

    internal static ReviewedNativeCatalogueQuerySource OrionSettlements(string configuration, string? blockscoutApiKey)
    {
        using var document = ParseConfiguration(configuration);
        var root = document.RootElement;
        var owner = ProjectionOwner(root, 2);
        var events = ThreeRecords(root, "events");
        var connection = new NativeConnection { ["events"] = events.GetRawText() };
        string? unavailable = null;
        try
        {
            BlockscoutApi.RequireKey(new Uri(BlockscoutApi.DefaultBaseUrl), blockscoutApiKey!);
            // The reader only ever calls the fixed Blockscout host, so this node's own key may be used.
            connection["apiKey"] = blockscoutApiKey!;
        }
        catch (BlockscoutRefusedException refusal) { unavailable = refusal.Message; }
        var orion = new ReviewedNativeCatalogueQuerySource(new OrionNativeTradeReader(), "orion-ethereum-trades", owner, connection,
            events.EnumerateArray().Select(entry => entry.GetProperty("transactionHash").GetString()!.ToLowerInvariant()
                + ":" + entry.GetProperty("logIndex").GetInt32().ToString(CultureInfo.InvariantCulture)),
            "Orion Exchange settlement", "Reviewed finalized Orion Exchange settlement metadata.");
        orion.unavailable = unavailable;
        return orion;
    }

    private ReviewedNativeCatalogueQuerySource(INativeDataImportProvider reader, string source, Guid owner,
        NativeConnection connection, IEnumerable<string> nativeKeys, string recordLabel, string description,
        string? identityScope = null)
    {
        this.reader = reader;
        this.source = source;
        this.owner = owner;
        this.connection = connection;
        this.recordLabel = recordLabel;
        _ = reader.DescribeNativeConnection(connection);
        identities = nativeKeys.ToDictionary(key => key, key => LogicalId(identityScope ?? source, key), StringComparer.Ordinal);
        this.expectedNativeRows = identities.Count;

        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = description;
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadVerifiedAsync, identities.Count,
            identities.Values.ToHashSet());
    }

    private static JsonDocument ParseConfiguration(string configuration)
    {
        if (Encoding.UTF8.GetByteCount(configuration) > 4096)
            throw new ArgumentException("The reviewed native catalogue exceeds its configuration budget.");
        return JsonDocument.Parse(configuration, new JsonDocumentOptions { MaxDepth = 5 });
    }

    private static Guid ProjectionOwner(JsonElement root, int propertyCount)
    {
        if (root.EnumerateObject().Count() != propertyCount ||
            !Guid.TryParseExact(root.GetProperty("sourceOwner").GetString(), "D", out var owner) ||
            owner == Guid.Empty)
            throw new ArgumentException("The reviewed native catalogue requires an explicit projection owner.");
        return owner;
    }

    private static JsonElement ThreeRecords(JsonElement root, string field)
    {
        var records = root.GetProperty(field);
        if (records.ValueKind != JsonValueKind.Array || records.GetArrayLength() != 3)
            throw new ArgumentException("The browser catalogue requires exactly three reviewed native records.");
        return records;
    }

    public ProviderType QueryProviderType => reader.NativeDataProviderType;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        await activationGate.WaitAsync(cancellationToken);
        try
        {
            IsProviderActivated = false;
            if (unavailable != null)
                return new(false) { IsError = true, ErrorCode = "CQL_SOURCE_UNAVAILABLE", Message = unavailable };
            var result = await reader.ReadNativeRecordsAsync(source, null, expectedNativeRows, connection, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.IsError)
                return new(false) { IsError = true, ErrorCode = result.ErrorCode,
                    Message = $"The native {ProviderName} catalogue read failed." };

            var rows = result.Result?.Records;
            var reviewedRows = rows?.Where(row => identities.ContainsKey(row.NativeKey)).ToArray();
            if (rows == null || rows.Count != expectedNativeRows || result.Result!.ContinuationToken != null ||
                reviewedRows == null || reviewedRows.Length != identities.Count ||
                !identities.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(reviewedRows.Select(row => row.NativeKey)))
                return new(false) { IsError = true, ErrorCode = "CQL_NATIVE_CATALOGUE_MISMATCH",
                    Message = "The complete reviewed native catalogue was not returned." };

            verified = reviewedRows.ToDictionary(row => identities[row.NativeKey], row => JsonSerializer.Serialize(new
            {
                id = identities[row.NativeKey], createdByAvatarId = owner, isPublic = true, holonType = 0,
                name = recordLabel + " " + row.NativeKey,
                description = ProviderDescription,
                metaData = row.Fields
            }));
            IsProviderActivated = true;
            return new(true);
        }
        finally
        {
            activationGate.Release();
        }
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

    private Task<string> ReadVerifiedAsync(Guid id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (verified?.TryGetValue(id, out var payload) != true)
            throw new InvalidDataException("The selected holon is outside the verified native catalogue.");
        return Task.FromResult(payload);
    }

    private static Guid LogicalId(string source, string key) =>
        Guid.ParseExact(Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(source + ":" + key)).AsSpan(0, 16)), "N");
}
