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

internal sealed class InfuraEthereumFinalizedBlockQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation
{
    private const string Source = "infura-ethereum-finalized-blocks";
    private const string EarlierHash = "0x0e42ed6929ae5178e03ad73fec225dd0dceace864efda637a64b7d6074ab04bc";
    private const string FirstAdjacentHash = "0xe52523d65054dcb0285fee8409e42de0dd8a237dce8689d2778ef3d84c309156";
    private const string SecondAdjacentHash = "0xf6a00ec06b11da4a8a449feb5ffa63b5511b42b391798a70a5c356ba8fb21168";
    private static readonly long[] Heights = [19694600, 24031164, 24031165];
    private readonly Guid owner;
    private readonly NativeConnection connection;
    private readonly InfuraNativeBlockReader reader = new();
    private readonly BoundedPublicKeyValueQuery query;
    private readonly SemaphoreSlim activationGate = new(1, 1);
    private volatile IReadOnlyDictionary<Guid, string>? verified;

    internal InfuraEthereumFinalizedBlockQuerySource(Guid owner, string projectId, string? projectSecret)
    {
        this.owner = owner;
        connection = new NativeConnection
        {
            ["projectId"] = projectId,
            ["heights"] = string.Join(",", Heights.Select(HeightText))
        };
        if (!string.IsNullOrEmpty(projectSecret))
            connection["projectSecret"] = projectSecret;
        _ = reader.DescribeNativeConnection(connection);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Reviewed finalized Ethereum block metadata read through Infura.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadVerifiedAsync, Heights.Length,
            Heights.Select(LogicalId).ToHashSet());
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.InfuraOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        await activationGate.WaitAsync(cancellationToken);
        try
        {
            // Finalized, pinned records can be served without consuming another shared RPC request.
            if (verified == null)
            {
                var result = await reader.ReadNativeRecordsAsync(Source, null, Heights.Length, connection, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (result.IsError)
                    return new(false) { IsError = true, ErrorCode = result.ErrorCode,
                        Message = "The native Infura finalized block read failed." };

                var rows = result.Result?.Records;
                if (rows == null || rows.Count != Heights.Length ||
                    !rows.Select(row => row.NativeKey).SequenceEqual(Heights.Select(HeightText)) ||
                    !Equals(rows[1].Fields["EthereumBlockHash"], FirstAdjacentHash) ||
                    !Equals(rows[2].Fields["EthereumParentHash"], FirstAdjacentHash) ||
                    !Equals(rows[2].Fields["EthereumBlockHash"], SecondAdjacentHash) ||
                    !Equals(rows[0].Fields["EthereumBlockHash"], EarlierHash))
                    return new(false) { IsError = true, ErrorCode = "CQL_INFURA_CATALOGUE_MISMATCH",
                        Message = "Infura did not return the reviewed finalized Ethereum block catalogue." };

                verified = Heights.Zip(rows, (height, row) => new
                {
                    Id = LogicalId(height),
                    Payload = JsonSerializer.Serialize(new
                    {
                        id = LogicalId(height), createdByAvatarId = owner, isPublic = true, holonType = 0,
                        name = "Ethereum block " + HeightText(height),
                        description = "Finalized Ethereum block metadata read through Infura",
                        metaData = row.Fields.Where(field => field.Key != "name")
                            .ToDictionary(field => field.Key, field => field.Value)
                    })
                }).ToDictionary(item => item.Id, item => item.Payload);
            }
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
            throw new InvalidDataException("The selected holon is outside the verified Infura block catalogue.");
        return Task.FromResult(payload);
    }

    private static string HeightText(long height) => height.ToString(CultureInfo.InvariantCulture);

    private static Guid LogicalId(long height) =>
        Guid.ParseExact(Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(Source + ":" + HeightText(height))).AsSpan(0, 16)), "N");
}
