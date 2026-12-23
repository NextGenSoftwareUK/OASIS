using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal Task<OASISResult<Holon>> SaveCapturedHolonAsync(Holon holon,bool updating,bool synchronous,
        bool preserveChildren,PlannedHolonWrite childRoleWrite)
        => MongoNativeRecordWriter.SaveAsync(_dbContext.Holon,holon,updating,synchronous,preserveChildren,
            childRoleWrite:childRoleWrite);

    /// <summary>An ordinary save carries no expected revision, so losing the compare-and-set to an overlapping save means
    /// reading the record again and writing on top of it (the last save wins), with the same bounded backoff as transactions.
    /// Conditional saves go elsewhere and are never retried.</summary>
    private async Task<OASISResult<Holon>> SaveNativeHolonAsync(Holon holon,bool updating,bool synchronous,bool preserveChildren=false)
    {
        for(var attempt=1;;attempt++)
        {
            var result=await MongoNativeRecordWriter.SaveAsync(_dbContext.Holon,holon,updating,synchronous,preserveChildren).ConfigureAwait(false);
            if(!updating || !result.IsError || result.Exception?.Message!=MongoNativeRecordWriter.ChangedAfterObservation
                || attempt>=MongoTransactionRetry.MaxAttempts) return result;
            await MongoTransactionRetry.Delay(attempt,CancellationToken.None).ConfigureAwait(false);
        }
    }
}
