using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS
{
    private async Task<OASISResult<IEnumerable<IHolon>>> ApplyReplicaAsync(CommittedHolonReplicaRequest request,
        bool initialize, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken)
        => ClassifyReplicaWrite(await ApplyReplicaWriteAsync(request, initialize, expectedStorage, cancellationToken)
            .ConfigureAwait(false));

    /// <summary>A write met by an election or a step-down was not refused: the store could not take it. An uncertain commit keeps its own outcome.</summary>
    internal static OASISResult<IEnumerable<IHolon>> ClassifyReplicaWrite(OASISResult<IEnumerable<IHolon>> result)
    {
        // An election during a write in a transaction is labelled like a write conflict, so it arrives as
        // COSMIC_CONCURRENT_WRITE; only an election exception below tells it from a real conflict.
        if (result is { IsError: true, ErrorCode: "COSMIC_REPLICA_WRITE_FAILED" or "COSMIC_REPLICA_WRITE_INVALID"
                or "COSMIC_CONCURRENT_WRITE" }
            && !NativeMutationReconciliation.IsRequired(result.Exception) && CouldNotBeWritten(result.Exception))
            result.ErrorCode = "COSMIC_REPLICA_TARGET_UNREACHABLE";
        return result;
    }

    private static bool CouldNotBeWritten(Exception cause)
        => cause switch
        {
            null => false,
            MongoNotPrimaryException or MongoNodeIsRecoveringException => true,
            AggregateException aggregate => aggregate.InnerExceptions.Any(CouldNotBeWritten),
            _ => CouldNotBeWritten(cause.InnerException)
        };
}
