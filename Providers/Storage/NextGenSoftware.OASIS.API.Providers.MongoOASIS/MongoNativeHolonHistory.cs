using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NativeHolon=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

// The enclosing record's BSON CAS/transaction commits this archive with its replacement.
// Versions remain caller-owned; provider revision IDs are not logical version numbers.
internal static class MongoNativeHolonHistory
{
    internal const string Field="OasisHolonRevisionArchive";

    private static IHolon Current(BsonDocument document)
    {
        var current=Helpers.DataHelper.ConvertMongoEntityToOASISHolon(BsonSerializer.Deserialize<NativeHolon>(document),true);
        if(current==null || current.Id==Guid.Empty || current.Version<0)
            throw new InvalidDataException("Mongo current holon identity/version is invalid.");
        return current;
    }

    internal static IReadOnlyList<IHolon> Read(BsonDocument document,bool requireUniqueLogicalVersions=true,int? selectedVersion=null)
        =>Read(document,Current,StoredRecordJson.DeserializeStoredHolon,requireUniqueLogicalVersions,selectedVersion);

    // Share archive validation/staging across native families without converting
    // account records into holons (IAvatar only implements IHolonBase).
    internal static IReadOnlyList<T> Read<T>(BsonDocument document,Func<BsonDocument,T> decode,
        Func<string,T> decodeLegacy,bool requireUniqueLogicalVersions=true,int? selectedVersion=null) where T:IHolonBase
    {
        var current=Validate(decode(document));
        var records=new List<T>();
        if(document.TryGetValue(Field,out var value))
        {
            if(!value.IsBsonDocument || value.AsBsonDocument.ElementCount!=2
                || !value.AsBsonDocument.TryGetValue("schema",out var schema) || !schema.IsInt32 || (schema.AsInt32!=1 && schema.AsInt32!=2)
                || !value.AsBsonDocument.TryGetValue("records",out var entries) || !entries.IsBsonArray)
                throw new InvalidDataException("Malformed Mongo holon revision archive.");
            foreach(var entry in entries.AsBsonArray)
            {
                if(!entry.IsBsonDocument || entry.AsBsonDocument.ElementCount!=2
                    || !entry.AsBsonDocument.TryGetValue("sha256",out var digest) || !digest.IsString)
                    throw new InvalidDataException("Mongo archived holon checksum or envelope is invalid.");
                T record;
                if(entry.AsBsonDocument.TryGetValue("bson",out var snapshot))
                {
                    if(schema.AsInt32!=2 || !snapshot.IsBsonDocument || snapshot.AsBsonDocument.Contains(Field)
                        || Convert.ToHexString(SHA256.HashData(snapshot.AsBsonDocument.ToBson()))!=digest.AsString)
                        throw new InvalidDataException("Mongo archived BSON snapshot checksum or envelope is invalid.");
                    record=Validate(decode(snapshot.AsBsonDocument));
                }
                else if(entry.AsBsonDocument.TryGetValue("json",out var json) && json.IsString)
                {
                    // Explicit earlier format: preserve its raw JSON, never guess BSON date types.
                    if(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json.AsString)))!=digest.AsString)
                        throw new InvalidDataException("Mongo archived JSON snapshot checksum is invalid.");
                    record=decodeLegacy(json.AsString);
                }
                else throw new InvalidDataException("Unknown Mongo archived snapshot format.");
                if(record==null || record.Id!=current.Id || record.Version<0 || record.Version>current.Version)
                    throw new InvalidDataException("Mongo archived holon identity/version differs from its record.");
                records.Add(record);
            }
        }
        records.Add(current);
        if(!requireUniqueLogicalVersions)return records;
        var distinct=new List<T>();
        foreach(var group in records.Where(record=>!selectedVersion.HasValue || record.Version==selectedVersion.Value).GroupBy(record=>record.Version))
        {
            var first=group.First();
            foreach(var candidate in group.Skip(1))
                if(!StoredRecordPayloadEquality.Equivalent(StoredRecordJson.CaptureRuntimeToken(first),StoredRecordJson.CaptureRuntimeToken(candidate)))
                    throw new InvalidDataException($"Mongo record {current.Id:D} has multiple native revisions for logical version {group.Key}.");
            distinct.Add(first);
        }
        return distinct.OrderBy(record=>record.Version).ToArray();
    }

    /// <summary>X08 retention: a replacement archive without the selected logical versions below current.
    /// Existing evidence is validated first; kept entries stay byte-for-byte. Null when nothing is selected.</summary>
    internal static (BsonDocument Archive,IReadOnlyList<int> Pruned,long Bytes)? Prune(BsonDocument document,ISet<int> versions)
    {
        var current=Current(document);
        Read(document,requireUniqueLogicalVersions:false);
        if(!document.TryGetValue(Field,out var archive))return null;
        var kept=new BsonArray();var pruned=new List<int>();long bytes=0;
        foreach(var entry in archive["records"].AsBsonArray)
        {
            var record=entry.AsBsonDocument.TryGetValue("bson",out var snapshot)?Current(snapshot.AsBsonDocument)
                :StoredRecordJson.DeserializeStoredHolon(entry["json"].AsString);
            if(record.Version<current.Version&&versions.Contains(record.Version)){pruned.Add(record.Version);bytes+=entry.AsBsonDocument.ToBson().LongLength;}
            else kept.Add(entry);
        }
        if(pruned.Count==0)return null;
        return (new BsonDocument{{"schema",archive["schema"].AsInt32},{"records",kept}},pruned.Distinct().OrderBy(version=>version).ToArray(),bytes);
    }

    internal static void Stage(BsonDocument replacement,BsonDocument observed)
        =>Stage(replacement,observed,Current,StoredRecordJson.DeserializeStoredHolon);

    /// <summary>Stages the archive for a holon save, or, when the holon's metadata asks for current-version-only storage
    /// (<see cref="HolonRevisionHistory"/>), keeps the archive it already has unchanged and adds no snapshot of the
    /// version being replaced. The same identity and forward-only version checks apply either way.</summary>
    internal static void Stage(BsonDocument replacement,BsonDocument observed,IDictionary<string,object> metaData)
        =>Stage(replacement,observed,Current,StoredRecordJson.DeserializeStoredHolon,
            archiveReplaced:!HolonRevisionHistory.IsCurrentOnly(metaData));

    private static T Validate<T>(T record) where T:IHolonBase
    {
        if(record is null || record.Id==Guid.Empty || record.Version<0)
            throw new InvalidDataException("Mongo current record identity/version is invalid.");
        return record;
    }

    internal static void Stage<T>(BsonDocument replacement,BsonDocument observed,
        Func<BsonDocument,T> decode,Func<string,T> decodeLegacy,bool archiveReplaced=true) where T:IHolonBase
    {
        // Validate existing evidence before allowing any replacement to overwrite it.
        var records=Read(observed,decode,decodeLegacy,requireUniqueLogicalVersions:false);
        var proposed=Validate(decode(replacement));
        if(proposed.Id!=records[0].Id)
            throw new InvalidDataException("Mongo replacement changed the archived public identity.");
        if(records.Any(record=>record.Version>proposed.Version))
            throw new InvalidDataException("Mongo replacement would move logical history backwards.");
        // Retain earlier immutable entries byte-for-byte; do not reserialize them through JSON.
        var entries=observed.TryGetValue(Field,out var archive)?archive["records"].AsBsonArray.DeepClone().AsBsonArray:new BsonArray();
        if(!archiveReplaced)
        {
            // Current-version-only holon: no snapshot of the replaced version. Evidence that already exists stays as it was.
            if(observed.TryGetValue(Field,out var existing))replacement[Field]=existing.DeepClone();
            return;
        }
        var snapshot=observed.DeepClone().AsBsonDocument;snapshot.Remove(Field);
        entries.Add(new BsonDocument{{"bson",snapshot},{"sha256",Convert.ToHexString(SHA256.HashData(snapshot.ToBson()))}});
        replacement[Field]=new BsonDocument{{"schema",2},{"records",entries}};
    }
}
