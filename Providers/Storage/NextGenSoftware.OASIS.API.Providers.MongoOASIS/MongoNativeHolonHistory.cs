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

// History lives in version records (MongoHolonVersionStore), one per archived revision, written BEFORE the
// record's own compare-and-set replace (idempotent by _id). A record may still hold an embedded archive written by
// earlier builds: it is read as before, carried forward unchanged and never extended (migration moves it out).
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

    internal static IReadOnlyList<IHolon> Read(BsonDocument document,bool requireUniqueLogicalVersions=true,int? selectedVersion=null,IEnumerable<BsonDocument> versions=null)
        =>Read(document,Current,StoredRecordJson.DeserializeStoredHolon,requireUniqueLogicalVersions,selectedVersion,versions);

    // Share archive validation/staging across native families without converting
    // account records into holons (IAvatar only implements IHolonBase).
    // "versions" are the record's version records from the sibling collection; the embedded archive is the legacy form.
    internal static IReadOnlyList<T> Read<T>(BsonDocument document,Func<BsonDocument,T> decode,
        Func<string,T> decodeLegacy,bool requireUniqueLogicalVersions=true,int? selectedVersion=null,IEnumerable<BsonDocument> versions=null) where T:IHolonBase
    {
        if(document.Contains(MongoHolonVersionStore.PendingField)){document=document.DeepClone().AsBsonDocument;document.Remove(MongoHolonVersionStore.PendingField);}
        var current=Validate(decode(document));
        var records=new List<T>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        void Check(T record)
        {
            if(record==null || record.Id!=current.Id || record.Version<0 || record.Version>current.Version)
                throw new InvalidDataException("Mongo archived holon identity/version differs from its record.");
            records.Add(record);
        }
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
                seen.Add(digest.AsString);
                if(entry.AsBsonDocument.TryGetValue("bson",out var snapshot))
                {
                    if(schema.AsInt32!=2 || !snapshot.IsBsonDocument || snapshot.AsBsonDocument.Contains(Field)
                        || Convert.ToHexString(SHA256.HashData(snapshot.AsBsonDocument.ToBson()))!=digest.AsString)
                        throw new InvalidDataException("Mongo archived BSON snapshot checksum or envelope is invalid.");
                    Check(Validate(decode(snapshot.AsBsonDocument)));
                }
                else if(entry.AsBsonDocument.TryGetValue("json",out var json) && json.IsString)
                {
                    // Explicit earlier format: preserve its raw JSON, never guess BSON date types.
                    if(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json.AsString)))!=digest.AsString)
                        throw new InvalidDataException("Mongo archived JSON snapshot checksum is invalid.");
                    Check(decodeLegacy(json.AsString));
                }
                else throw new InvalidDataException("Unknown Mongo archived snapshot format.");
            }
        }
        if(versions!=null)
        {
            document.TryGetValue("_id",out var key);
            foreach(var row in versions)
            {
                if(!row.TryGetValue("sha256",out var digest) || !digest.IsString || !row.TryGetValue("bson",out var snapshot) || !snapshot.IsBsonDocument
                    || !row.TryGetValue("Key",out var rowKey) || key==null || rowKey!=key
                    || snapshot.AsBsonDocument.Contains(Field)
                    || !snapshot.AsBsonDocument.TryGetValue("_id",out var snapshotKey) || snapshotKey!=key
                    || Convert.ToHexString(SHA256.HashData(snapshot.AsBsonDocument.ToBson()))!=digest.AsString)
                    throw new InvalidDataException("Mongo version record checksum, key or envelope is invalid.");
                if(!seen.Add(digest.AsString))continue; // a record being migrated may exist in both forms
                Check(Validate(decode(snapshot.AsBsonDocument)));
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

    /// <summary>Stages the observed record's history on the replacement. Returns true when a version record is pending
    /// (attached to the replacement; the writer MUST call MongoHolonVersionStore.Flush(Async) before its replace).</summary>
    internal static bool Stage(BsonDocument replacement,BsonDocument observed,bool retainHistory=true)
        =>Stage(replacement,observed,Current,StoredRecordJson.DeserializeStoredHolon,retainHistory);

    private static T Validate<T>(T record) where T:IHolonBase
    {
        if(record is null || record.Id==Guid.Empty || record.Version<0)
            throw new InvalidDataException("Mongo current record identity/version is invalid.");
        return record;
    }


    // A holon that asks for current-version-only storage (Core HolonRevisionHistory, metadata oasis_revision_history)
    // gets no new version record: identity and forward-only checks still run, and history that already exists stays.
    internal static bool Stage<T>(BsonDocument replacement,BsonDocument observed,
        Func<BsonDocument,T> decode,Func<string,T> decodeLegacy,bool retainHistory=true) where T:IHolonBase
    {
        // Validate the observed record and its embedded evidence before allowing any replacement to overwrite it.
        // Archived revisions never exceed the current one (Read enforces it), so current <= proposed bounds all history.
        var records=Read(observed,decode,decodeLegacy,requireUniqueLogicalVersions:false);
        var proposed=Validate(decode(replacement));
        var observedCurrent=records[records.Count-1];
        if(proposed.Id!=observedCurrent.Id)
            throw new InvalidDataException("Mongo replacement changed the archived public identity.");
        if(records.Any(record=>record.Version>proposed.Version))
            throw new InvalidDataException("Mongo replacement would move logical history backwards.");
        if(observed.TryGetValue(Field,out var archive))replacement[Field]=archive.DeepClone();else replacement.Remove(Field);
        if(!retainHistory || HolonRevisionHistory.IsCurrentOnly(proposed.MetaData))return false;
        var snapshot=observed.DeepClone().AsBsonDocument;snapshot.Remove(Field);snapshot.Remove(MongoHolonVersionStore.PendingField);
        if(!observed.TryGetValue("_id",out var key))throw new InvalidDataException("Mongo record has no native identity.");
        MongoHolonVersionStore.Attach(replacement,MongoHolonVersionStore.NewEntry(snapshot,key,observedCurrent.Version));
        return true;
    }
}
