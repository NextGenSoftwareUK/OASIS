using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal Task<OASISResult<Holon>> SaveCapturedHolonAsync(Holon holon,bool updating,bool synchronous,
        bool preserveChildren,PlannedHolonWrite childRoleWrite)
        => MarkThenSaveAsync(holon,updating,synchronous,preserveChildren,childRoleWrite);

    private Task<OASISResult<Holon>> SaveNativeHolonAsync(Holon holon,bool updating,bool synchronous,bool preserveChildren=false)
        => MarkThenSaveAsync(holon,updating,synchronous,preserveChildren,null);

    // These saves queue nothing, so replica files stop counting as complete before the record changes.
    private async Task<OASISResult<Holon>> MarkThenSaveAsync(Holon holon,bool updating,bool synchronous,
        bool preserveChildren,PlannedHolonWrite childRoleWrite)
    {
        try
        {
            if(synchronous) MongoDestinationBindings.MarkBeforeWrite(_dbContext.MongoDB);
            else await MongoDestinationBindings.MarkBeforeWriteAsync(_dbContext.MongoDB).ConfigureAwait(false);
        }
        catch(System.Exception cause)
        {
            return new OASISResult<Holon>{IsError=true,ErrorCount=1,Exception=cause,
                Message="Mongo record save failed: replica files could not be marked. Nothing was written."};
        }
        return await MongoNativeRecordWriter.SaveAsync(_dbContext.Holon,holon,updating,synchronous,preserveChildren,
            childRoleWrite:childRoleWrite).ConfigureAwait(false);
    }
}
