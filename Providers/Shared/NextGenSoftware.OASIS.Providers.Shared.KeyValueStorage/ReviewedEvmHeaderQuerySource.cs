using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ProviderCategory = NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Explicit stable public block catalogues with no wallet or write authority.</summary>
public sealed class ReviewedEvmHeaderQuerySource : KeyValueStorageProviderBase, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string Source = "reviewed-evm-block-header";
    private sealed record Chain(PType Provider, string Name, Uri Rpc, string ChainId, string Genesis,
        ReviewedEvmReadClient.Block[] Headers);

    private static readonly Dictionary<PType, Chain> Chains = new()
    {
        [PType.PolygonOASIS] = new(PType.PolygonOASIS, "Polygon",
            new Uri("https://polygon-bor-rpc.publicnode.com/"), "0x89",
            "0xa9c28ce2141b56c474f1dc504bee9b01eb1bd7d1a507580d5519d4437a97de1b",
            [
                new("0x1", "0x7f74e249fcd86692b44aaba4ea742d7825805a19a86646f27cd934dde9fd726b"),
                new("0x2", "0x4f72c4a4e1c69b3035f1d3f3e4685230c1d7802a215f9594a0c915abdec57f50"),
                new("0x3", "0x449afa8d9ea4c39c65a508414aa1b1110a225e2d8d4a86d40e5f8ae23103186a")
            ]),
        [PType.ArbitrumOASIS] = new(PType.ArbitrumOASIS, "Arbitrum One",
            new Uri("https://arbitrum-one-rpc.publicnode.com/"), "0xa4b1",
            "0x7ee576b35482195fc49205cec9af72ce14f003b9ae69f6ba0faef4514be8b442",
            [
                new("0x1", "0xe0594250efac73640aeff78ec40aaaaa87f91edb54e5af926ee71a32ef32da34"),
                new("0x2", "0xb19bba5e4d767c845f1719a9e4b0a1e80b47db90c52c707ac22330c28e9f69fc"),
                new("0x3", "0x5b7be82ae165c66bdf727c54822ef9023440d4750e8a583f786ad00c820c9eb0")
            ]),
    };

    private readonly HeaderBackend native;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public static ReviewedEvmHeaderQuerySource ForReviewedTeachingCatalogue(PType provider, Guid owner)
    {
        if (owner == Guid.Empty || !Chains.TryGetValue(provider, out var chain))
            throw new ArgumentException("The EVM header reader requires an explicit reviewed chain and teaching owner.");
        return new(new HeaderBackend(chain, owner), chain, owner);
    }

    private ReviewedEvmHeaderQuerySource(HeaderBackend backend, Chain chain, Guid owner) : base(backend)
    {
        native = backend;
        ProviderName = chain.Name + " block headers";
        ProviderDescription = "Reviewed public canonical EVM block headers";
        ProviderType = new NextGenSoftware.Utilities.EnumValue<PType>(chain.Provider);
        ProviderCategory = new NextGenSoftware.Utilities.EnumValue<ProviderCategory>(NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.Network);
        probe = NativeRecordHolonMapper.StableHolonId(owner, chain.Provider, Source, chain.Headers[0].Number);
        query = new(chain.Provider, backend.ReadAsync, 2);
    }

    public PType QueryProviderType => ProviderType.Value;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync();

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
    {
        IsProviderActivated = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            await native.VerifyAsync(deadline.Token);
            var result = await query.VerifyProbeAsync(probe, deadline.Token);
            IsProviderActivated = !result.IsError && result.Result;
            return result;
        }
        catch (Exception error)
        {
            return new(false)
            {
                IsError = true,
                ErrorCount = 1,
                Exception = error,
                ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                Message = "The reviewed EVM chain identity could not be verified."
            };
        }
    }

    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
        => query.ExecuteAsync(plan, maximumResults, IsProviderActivated, IsVersionControlEnabled, cancellationToken);

    public void Dispose()
    {
        IsProviderActivated = false;
        native.Dispose();
    }

    private sealed class HeaderBackend(Chain chain, Guid owner) : IKeyValueBackend, IDisposable
    {
        public bool IsReadOnly => true;
        private readonly ReviewedEvmReadClient client = new();
        private readonly Dictionary<Guid, ReviewedEvmReadClient.Block> headers =
            chain.Headers.ToDictionary(header => NativeRecordHolonMapper.StableHolonId(owner, chain.Provider, Source, header.Number));

        public Task VerifyAsync(CancellationToken token = default)
            => client.VerifyChainAsync(chain.Rpc, chain.ChainId, chain.Genesis, token);

        public async Task<string> ReadAsync(Guid id, CancellationToken token)
        {
            if (!headers.TryGetValue(id, out var expected))
                throw new InvalidDataException("The EVM block is outside its reviewed catalogue.");
            var header = await client.VerifyCanonicalBlockAsync(chain.Rpc, expected, token);
            var record = new NativeRecord(Source, header.Number, new Dictionary<string, object>
            {
                ["name"] = chain.Name + " block " + header.Number,
                ["EvmChainId"] = chain.ChainId,
                ["EvmBlockNumber"] = header.Number,
                ["EvmBlockHash"] = header.Hash
            });
            var mapped = NativeRecordHolonMapper.CreateHolon(owner, chain.Provider, record, NativeDataMapping.ForSource(Source));
            if (mapped.IsError) throw new InvalidDataException(mapped.ErrorCode);
            mapped.Result.CreatedByAvatarId = owner;
            mapped.Result.IsPublic = true;
            return OasisJson.Serialize(mapped.Result);
        }

        public Task<string> GetAsync(string key, CancellationToken token = default)
            => Task.FromException<string>(new NotSupportedException("Use an admitted exact EVM header CQL plan."));
        public Task PutAsync(string key, string value, CancellationToken token = default) => Unsupported();
        public Task DeleteAsync(string key, CancellationToken token = default) => Unsupported();
        public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken token = default)
            => Task.FromException<IReadOnlyList<string>>(new NotSupportedException("The reviewed EVM header source does not scan blocks."));
        private static Task Unsupported() => Task.FromException(new NotSupportedException("Only exact canonical EVM block reads are available."));
        public void Dispose() => client.Dispose();
    }
}
