using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : ICosmicNativeReadProvider
{
    CosmicNativeReadDialect ICosmicNativeReadProvider.NativeReadDialect => CosmicNativeReadDialect.MongoAggregation;

    /// <summary>Q58: a raw aggregation pipeline appended after the plan's mandatory visibility source stages.</summary>
    public async Task<OASISResult<IReadOnlyList<Guid>>> ExecuteNativeReadAsync<T>(CosmicQueryPlan<T> visible, CosmicNativeRead read,
        int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<Guid>> Refused(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        if (visible == null || visible.Targets.Count != 1 || visible.Targets[0].Provider != Core.Enums.ProviderType.MongoDBOASIS)
            return Refused("CQL_PLAN_INVALID", "MongoDB native reads require an exclusively MongoDB plan.");
        if (read == null || read.Dialect != CosmicNativeReadDialect.MongoAggregation)
            return Refused("CQL_CAPABILITY_UNSUPPORTED", "MongoDB runs aggregation-pipeline native reads only.");
        if (maximumResults < 1 || maximumResults > 10000) return Refused("CQL_QUERY_LIMIT", "Result budget must be between one and 10,000.");
        var admission = CqlCapabilities.AdmitPlan(visible);
        if (admission.IsError) return Refused(admission.ErrorCode, admission.Message);
        if (!IsProviderActivated || _holonRepository is not HolonRepository repository)
            return Refused("CQL_PROVIDER_NOT_READY", "Activate MongoDB before a native read.");
        try
        {
            var source = new MongoCqlTranslator().CompileVisibleSource(visible.Query);
            var ids = await repository.ExecuteNativeReadAsync(source, read, maximumResults, cancellationToken).ConfigureAwait(false);
            return new OASISResult<IReadOnlyList<Guid>>(ids) { IsLoaded = true, LoadedCount = ids.Count };
        }
        catch (MongoNativeReadRefusedException cause) { return Refused("COSMIC_NATIVE_READ_REFUSED", cause.Message, cause); }
        catch (NotSupportedException cause) { return Refused("CQL_CAPABILITY_UNSUPPORTED", cause.Message, cause); }
        catch (MongoCommandException cause) { return Refused("COSMIC_NATIVE_READ_FAILED", "The MongoDB native read failed: " + cause.Message, cause); }
        catch (OperationCanceledException cause) { return Refused("CQL_QUERY_CANCELLED", "The native read was cancelled.", cause); }
    }
}
