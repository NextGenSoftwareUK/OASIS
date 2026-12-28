using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS
{
    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyReplicaAsync(CommittedHolonReplicaRequest request,
        bool initialize, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken)
        => ClassifyReplicaWrite(await ApplyReplicaWriteAsync(request, initialize, expectedStorage, cancellationToken)
            .ConfigureAwait(false));

    /// <summary>A write that met an unreachable cluster or a leader change was not refused: the store could not take it. An uncertain commit keeps its own outcome.</summary>
    internal static OASISResult<IEnumerable<IHolon>> ClassifyReplicaWrite(OASISResult<IEnumerable<IHolon>> result)
    {
        if (result is { IsError: true, ErrorCode: "COSMIC_REPLICA_WRITE_FAILED" or "COSMIC_REPLICA_WRITE_INVALID" }
            && !NativeMutationReconciliation.IsRequired(result.Exception) && CouldNotBeWritten(result.Exception))
            result.ErrorCode = "COSMIC_REPLICA_TARGET_UNREACHABLE";
        return result;
    }

    private static bool CouldNotBeWritten(Exception cause)
        => cause switch
        {
            null => false,
            ServiceUnavailableException or SessionExpiredException => true,
            AggregateException aggregate => aggregate.InnerExceptions.Any(CouldNotBeWritten),
            _ => CouldNotBeWritten(cause.InnerException)
        };
}
