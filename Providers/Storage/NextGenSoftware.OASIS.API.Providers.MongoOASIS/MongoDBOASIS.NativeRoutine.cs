using System;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : ICosmicNativeRoutineStorageProvider
{
    /// <summary>Q59: a reviewed aggregation-pipeline routine over the caller's visible rows, or a holon-free
    /// <c>$documents</c> computation, with parameters bound as aggregate <c>let</c> variables.</summary>
    public Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteCosmicNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
        CancellationToken cancellationToken = default)
        => ExecuteNativeRoutineAsync(invocation, null, cancellationToken);

    private async Task<OASISResult<CosmicNativeRoutinePacket>> ExecuteNativeRoutineAsync(CosmicNativeRoutineInvocation invocation,
        MongoHeldTransactionCommands held, CancellationToken cancellationToken)
    {
        OASISResult<CosmicNativeRoutinePacket> Refused(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        if (invocation?.Routine == null || invocation.Body == null || invocation.Parameters == null)
            return Refused("COSMIC_ROUTINE_INVALID", "An admitted routine invocation is required.");
        if (invocation.Routine.Access == CosmicNativeRoutineAccess.Writes) return Refused("COSMIC_ROUTINE_WRITE_UNSUPPORTED", "Write routines are not admitted.");
        if (!IsProviderActivated || _holonRepository is not HolonRepository repository)
            return Refused("CQL_PROVIDER_NOT_READY", "Activate MongoDB before a native routine.");
        if (held != null && !ReferenceEquals(repository, held.Repository))
            return Refused("COSMIC_TRANSACTION_SCOPE_INVALID", "The held native owner no longer matches this storage instance.");
        try
        {
            System.Collections.Generic.IReadOnlyList<MongoDB.Bson.BsonDocument> source = null;
            if (invocation.Routine.Access == CosmicNativeRoutineAccess.ReadsHolons)
            {
                var visible = invocation.Visible;
                if (visible == null || visible.Targets.Count != 1 || visible.Targets[0].Provider != Core.Enums.ProviderType.MongoDBOASIS || visible.Query.ReadAccess == null)
                    return Refused("CQL_PLAN_INVALID", "A holon-reading MongoDB routine requires the caller's exclusively MongoDB visible plan.");
                var admission = CqlCapabilities.AdmitPlan(visible);
                if (admission.IsError) return Refused(admission.ErrorCode, admission.Message);
                if (visible.Query.ConcreteTypeManifests.Count != 0)
                    return Refused("CQL_CAPABILITY_UNSUPPORTED", "Native routines run over plain holon sources, not concrete-type sources.");
                source = new MongoCqlTranslator().CompileRoutineSource(visible.Query);
            }
            var packet = await repository.ExecuteNativeRoutineAsync(source, invocation, held?.Session, held?.Remaining(), cancellationToken).ConfigureAwait(false);
            return new OASISResult<CosmicNativeRoutinePacket>(packet) { IsLoaded = true, LoadedCount = packet.Rows.Count };
        }
        catch (MongoNativeRoutineRefusedException cause) { return Refused(cause.Code, cause.Message, cause); }
        catch (NotSupportedException cause) { return Refused("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        catch (OperationCanceledException cause) { return Refused("CQL_QUERY_CANCELLED", "The routine was cancelled.", cause); }
        catch (TimeoutException cause) { return Refused("CQL_QUERY_TIMEOUT", cause.Message, cause); }
        catch (MongoExecutionTimeoutException cause) { return Refused("CQL_QUERY_TIMEOUT", "MongoDB exceeded the routine deadline.", cause); }
        catch (MongoCommandException cause) { return Refused("COSMIC_ROUTINE_FAILED", "The MongoDB routine failed: " + cause.Message, cause); }
    }
}
