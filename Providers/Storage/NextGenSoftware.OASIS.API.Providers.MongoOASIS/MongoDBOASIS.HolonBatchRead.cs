using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Holon=NextGenSoftware.OASIS.API.Core.Holons.Holon;
using NativeHolon=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;
using Repository=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories.HolonRepository;
using DataHelper=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers.DataHelper;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : IOASISBatchHolonReader
{
    // The same filters as LoadHolon (by id) and LoadHolonsForParent (type, not deleted), for many keys at once.
    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByIdsAsync(IReadOnlyCollection<Guid> ids)
        => ReadHolonBatchAsync(Builders<NativeHolon>.Filter.In(row=>row.HolonId,ids));

    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentsAsync(IReadOnlyCollection<Guid> parentIds,HolonType type)
        => ReadHolonBatchAsync(Repository.BuildHolonTypeFilter(type) & Builders<NativeHolon>.Filter.In(row=>row.ParentHolonId,parentIds));

    private async Task<OASISResult<IEnumerable<IHolon>>> ReadHolonBatchAsync(FilterDefinition<NativeHolon> filter)
    {
        var result=new OASISResult<IEnumerable<IHolon>>();
        try
        {
            if(_holonRepository is not Repository repository)throw new InvalidOperationException("The captured native holon repository is unavailable.");
            var documents=await repository.WithinCapturedHolonReadAsync(owner=>owner.ReadDocumentsAsync(filter),
                allowStandaloneLegacy:true).ConfigureAwait(false);
            var rows=documents.Select(document=>DataHelper.ConvertMongoEntityToOASISHolon(BsonSerializer.Deserialize<NativeHolon>(document),false))
                .Select(row=>(IHolon)OasisJson.Deserialize<Holon>(OasisJson.Serialize(row))).ToList();
            if(rows.GroupBy(row=>row.Id).Any(group=>group.Count()>1))throw new StorageIdentityAmbiguousException();
            result.Result=rows;result.IsLoaded=true;result.LoadedCount=rows.Count;
        }
        catch(Exception cause)
        {
            result.IsError=true;result.Exception=cause;result.Message="Mongo holon batch read failed.";
            if(cause is StorageIdentityAmbiguousException) result.ErrorCode=OASISResultErrorCodes.AmbiguousIdentity;
            else if(cause is InvalidDataException or FormatException) result.ErrorCode=Core.Helpers.StorageLifecycleConflictException.ErrorCode;
        }
        return result;
    }
}
