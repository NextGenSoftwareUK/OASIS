using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;

public partial class LocalFileOASIS : IStateBackedHolonReplicaProvider
{
    private HolonStateReplica? _replica;

    /// <summary>The shared receiver, outbox and caught-up mark over this provider's files.</summary>
    public HolonStateReplica Replica => LazyInitializer.EnsureInitialized(ref _replica,
        () => new HolonStateReplica(new LocalFileReplicaStore(_basePath, _holonDirectory), Core.Enums.ProviderType.LocalFileOASIS));
}
