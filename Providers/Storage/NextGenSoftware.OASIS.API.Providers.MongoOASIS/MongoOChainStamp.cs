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
        if (record is Holon next && OChainStamp.Exists(next.MetaData))
            Relink(next, observed == null ? null : BsonSerializer.Deserialize<Holon>(observed));
    }

    internal static void StampDeletion(Holon record)
    {
        if (!OChainStamp.Exists(record.MetaData)) return;
        var candidate = DataHelper.ConvertMongoEntityToOASISHolon(record, false);
        OChainStamper.StampDeletion(candidate);
        CopyStamp(candidate, record);
    }

    internal static void Relink(Holon next, Holon stored)
    {
        // A repair replaces only the record that was read as broken. The write that follows checks this same document again.
        OChainRepair.Require(next.HolonId, () => stored == null ? null : DataHelper.ConvertMongoEntityToOASISHolon(stored, false));
        if (stored == null || !OChainStamp.Exists(next.MetaData)) return;
        var candidate = DataHelper.ConvertMongoEntityToOASISHolon(next, false);
        if (!OChainStamper.Relink(candidate, DataHelper.ConvertMongoEntityToOASISHolon(stored, false))) return;
        CopyStamp(candidate, next);
    }

    private static void CopyStamp(Core.Interfaces.IHolon from, Holon to)
    {
        to.MetaData[OChainStamp.MetadataKey] = from.MetaData[OChainStamp.MetadataKey];
        if (from.MetaData.TryGetValue(OChainStamp.WindowKey, out var window)) to.MetaData[OChainStamp.WindowKey] = window;
    }
}
