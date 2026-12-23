using System.Collections.Generic;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

// Keeps an OCHAIN history in one line when two saves arrive together. It runs on the document observed by the same
// compare-and-swap (or transaction) that writes the new one, before the new one is serialized.
internal static class MongoOChainStamp
{
    internal static void Relink(HolonBase record, BsonDocument observed)
    {
        if (observed != null && record is Holon next && OChainStamp.Exists(next.MetaData))
            Relink(next, BsonSerializer.Deserialize<Holon>(observed));
    }

    internal static void Relink(Holon next, Holon stored)
    {
        if (stored == null || !OChainStamp.Exists(next.MetaData)) return;
        var candidate = DataHelper.ConvertMongoEntityToOASISHolon(next, false);
        if (!OChainStamper.Relink(candidate, DataHelper.ConvertMongoEntityToOASISHolon(stored, false))) return;
        next.MetaData[OChainStamp.MetadataKey] = candidate.MetaData[OChainStamp.MetadataKey];
        next.MetaData[OChainStamp.WindowKey] = candidate.MetaData[OChainStamp.WindowKey];
    }
}
