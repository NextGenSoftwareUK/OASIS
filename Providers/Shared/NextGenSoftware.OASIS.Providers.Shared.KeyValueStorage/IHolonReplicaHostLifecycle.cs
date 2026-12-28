using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage
{
    /// <summary>A source that knows which host each replica file belongs to, so it retires only replaced files.</summary>
    public interface IHolonReplicaHostLifecycle : IHolonReplicationDestinationLifecycle
    {
        /// <summary>Records that the file was seen at <paramref name="utcNow"/> by the host with the declared id
        /// <paramref name="hostInstanceId"/> (ONET.InstanceId), and returns the file's state. An earlier file of the same
        /// host, unseen for <paramref name="retireAfter"/>, is retired. A file not shown to be replaced is never retired,
        /// so with no host id nothing is. Pass an id only for a service declared single-instance.</summary>
        Task<OASISResult<HolonReplicaFileState>> RenewDestinationAsync(CosmicStorageIdentity target, TimeSpan retireAfter,
            string hostInstanceId, DateTime utcNow, CancellationToken cancellationToken = default);
    }
}
