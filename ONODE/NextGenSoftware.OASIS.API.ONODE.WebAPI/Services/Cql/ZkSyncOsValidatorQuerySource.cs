#nullable enable
using System;
using System.Collections.Generic;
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

internal sealed class ZkSyncOsValidatorQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation
{
    private const string Source = "zksync-sso-finalized-validators";
    private readonly Guid owner;
    private readonly NativeConnection connection;
    private readonly ZkSyncSsoNativeValidatorReader reader = new();
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Dictionary<string, Guid> identities;
    private readonly SemaphoreSlim activationGate = new(1, 1);
    private volatile IReadOnlyDictionary<Guid, string>? verified;

    internal ZkSyncOsValidatorQuerySource(string configuration)
    {
        if (Encoding.UTF8.GetByteCount(configuration) > 4096)
            throw new ArgumentException("The reviewed ZKsync OS catalogue exceeds its configuration budget.");
        using var document = JsonDocument.Parse(configuration, new JsonDocumentOptions { MaxDepth = 5 });
        var root = document.RootElement;
        if (root.EnumerateObject().Count() != 4 ||
            !Guid.TryParseExact(root.GetProperty("sourceOwner").GetString(), "D", out var sourceOwner) ||
            sourceOwner == Guid.Empty)
            throw new ArgumentException("The reviewed ZKsync OS catalogue requires an explicit projection owner.");

        owner = sourceOwner;
        var modules = root.GetProperty("modules");
        if (modules.ValueKind != JsonValueKind.Array || modules.GetArrayLength() != 3)
            throw new ArgumentException("The browser catalogue requires exactly three reviewed validators.");
        connection = new NativeConnection
        {
            ["rpcUrl"] = root.GetProperty("rpcUrl").GetString()!,
            ["chainId"] = root.GetProperty("chainId").GetString()!,
            ["genesisHash"] = root.GetProperty("genesisHash").GetString()!,
            ["modules"] = modules.GetRawText()
        };
        _ = reader.DescribeNativeConnection(connection);
        identities = modules.EnumerateArray()
            .Select(module => module.GetProperty("address").GetString()!)
            .ToDictionary(address => address, LogicalId, StringComparer.Ordinal);

        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Reviewed finalized ZKsync OS validator metadata.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadVerifiedAsync, identities.Count,
            identities.Values.ToHashSet());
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
            var result = await reader.ReadNativeRecordsAsync(Source, null, identities.Count, connection, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.IsError)
                return new(false) { IsError = true, ErrorCode = result.ErrorCode,
                    Message = "The native ZKsync OS validator read failed." };

            var rows = result.Result?.Records;
            if (rows == null || rows.Count != identities.Count || result.Result!.ContinuationToken != null ||
                !identities.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(rows.Select(row => row.NativeKey)))
                return new(false) { IsError = true, ErrorCode = "CQL_ZKSYNC_SSO_CATALOGUE_MISMATCH",
                    Message = "The complete reviewed ZKsync OS validator catalogue was not returned." };

            verified = rows.ToDictionary(row => identities[row.NativeKey], row => JsonSerializer.Serialize(new
            {
                id = identities[row.NativeKey], createdByAvatarId = owner, isPublic = true, holonType = 0,
                name = "ZKsync OS validator " + row.NativeKey,
                description = "Finalized metadata for an approved ZKsync OS validator",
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
            throw new InvalidDataException("The selected holon is outside the verified ZKsync OS validator catalogue.");
        return Task.FromResult(payload);
    }

    private static Guid LogicalId(string address) =>
        Guid.ParseExact(Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Source + ":" + address)).AsSpan(0, 16)), "N");
}
