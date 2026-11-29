using System;
using System.Collections.Generic;
using System.IO;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
public partial class HolonRepository
{
    private void ValidateConcreteReplicaBeforeImages(CosmicConcreteTypeWriteCapture target,
        IEnumerable<HolonModel> selected,IReadOnlyDictionary<string,HolonModel> before)
    {
        foreach(var model in selected)
        {
            var id=Guid.Parse(model.Id);
            var incoming=CosmicConcreteTypeRoute.ReadFrom(GetHolonFromEntity(model));
            if(incoming.IsError)throw new InvalidDataException(incoming.Message,incoming.Exception);
            before.TryGetValue(model.Id,out var previous);
            var actual=previous==null?null:CosmicConcreteTypeRoute.ReadFrom(GetHolonFromEntity(previous));
            if(actual?.IsError==true)throw new InvalidDataException(actual.Message,actual.Exception);
            CosmicConcreteTypeRoute captured=null;
            target?.Routes.TryGetValue(id,out captured);
            if(incoming.Result==null)
            {
                if(captured!=null||actual?.Result!=null)
                    throw new InvalidDataException("An untagged replica cannot flatten an existing physical concrete row.");
                continue;
            }
            if(captured==null||!captured.SameRoute(incoming.Result))
                throw new InvalidDataException("A concrete replica needs its actual enrolled target capture.");
            if(previous!=null&&(actual?.Result==null||!actual.Result.SameRoute(captured)))
                throw new InvalidDataException("Replica apply cannot implicitly migrate a flat row or move an existing native partition.");
        }
    }
}
