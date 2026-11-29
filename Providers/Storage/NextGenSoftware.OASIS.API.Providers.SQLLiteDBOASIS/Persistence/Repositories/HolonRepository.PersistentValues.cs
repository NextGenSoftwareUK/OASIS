using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    // These fields have one relational owner. The extension stores only the remaining
    // persistent Holon values; it cannot override a column or store runtime navigation.
    private static readonly HashSet<string> HolonColumnFields=new(StringComparer.Ordinal){
        nameof(IHolon.Id),nameof(IHolon.ParentHolonId),nameof(IHolon.Name),nameof(IHolon.Description),nameof(IHolon.HolonType),
        nameof(IHolon.Version),nameof(IHolon.VersionId),nameof(IHolon.PreviousVersionId),nameof(IHolon.IsActive),nameof(IHolon.IsPublic),
        nameof(IHolon.CustomHolonType),nameof(IHolon.CreatedDate),nameof(IHolon.CreatedByAvatarId),nameof(IHolon.ModifiedDate),
        nameof(IHolon.ModifiedByAvatarId),nameof(IHolon.DeletedDate),nameof(IHolon.DeletedByAvatarId),nameof(IHolon.CreatedProviderType),
        nameof(IHolon.CreatedOASISType),nameof(IHolon.DimensionLevel),nameof(IHolon.SubDimensionLevel),nameof(IHolon.MetaData),
        nameof(IHolon.ProviderUniqueStorageKey),nameof(IHolon.InstanceSavedOnProviderType)};

    private static string CaptureHolonPersistentValues(IHolon source)
    {
        // Shared graph planning already admitted and detached a compatible Holon subtype.
        // A second runtime-to-base projection would erase its declared persistent scalar fields.
        // The declared Holon serializer emits a root $type only for a derived Holon; legacy
        // canonical Holon extensions keep their existing absent-type shape.
        var record=source is Holon concrete?concrete:StoredRecordJson.Project<Holon>(source);
        var values=OasisJson.ParseStoredObject(StoredRecordJson.Serialize<Holon>(record));
        foreach(var field in HolonColumnFields)values.Remove(field);
        // The native column owns this provider's physical observation.
        if(values[nameof(IHolon.ProviderMetaData)] is JObject providers
            && providers[ProviderType.SQLLiteDBOASIS.ToString()] is JObject local)
            local.Remove(CosmicConcurrency.ProviderRevisionMetadataKey);
        return values.ToString(Formatting.None);
    }

    private static IHolon RestoreHolonPersistentValues(HolonModel model,Holon mapped)
    {
        try
        {
            var values=OasisJson.ParseStoredObject(model.PersistentValueJson ?? throw new InvalidDataException("Stored holon extension is missing."));
            if(values.Property(nameof(Holon.ChildRoleManifestJson)) is { } relationship)
            {
                if(relationship.Value.Type!=JTokenType.String)
                    throw new InvalidDataException("Stored relationship state must be canonical manifest JSON.");
                var manifest=HolonChildRoleManifestJson.Deserialize((string)relationship.Value);
                if(manifest.ParentId!=Guid.Parse(model.Id))throw new InvalidDataException("Stored relationship parent differs from record identity.");
            }
            // Only the canonical root type discriminator belongs to the extension. The existing
            // restricted storage binder and declared Holon decode below enforce allowed compatible
            // subtypes; no assembly/type discovery or alternate reader is introduced.
            var recordType=values.Property("$type");
            if(recordType!=null&&recordType.Value.Type!=JTokenType.String)
                throw new InvalidDataException("Stored holon extension type must be canonical text.");
            if(values.Properties().Any(property=>HolonColumnFields.Contains(property.Name)
                || property.Name.StartsWith("$",StringComparison.Ordinal)&&property.Name!="$type"))
                throw new InvalidDataException("Stored holon extension overlaps relational or serializer-owned fields.");
            if(values[nameof(IHolon.ProviderMetaData)] is JObject providers
                && providers[ProviderType.SQLLiteDBOASIS.ToString()] is JObject local
                && local.Property(CosmicConcurrency.ProviderRevisionMetadataKey)!=null)
                throw new InvalidDataException("Stored holon extension contains a duplicate native revision observation.");
            var document=OasisJson.ParseStoredObject(StoredRecordJson.Serialize(mapped));
            foreach(var property in values.Properties())document[property.Name]=property.Value.DeepClone();
            var restored=StoredRecordJson.DeserializeStored<Holon>(document.ToString(Formatting.None))
                ?? throw new InvalidDataException("Stored holon extension has no canonical value.");
            var roundTrip=OasisJson.ParseStoredObject(StoredRecordJson.Serialize<Holon>(restored));
            if(recordType!=null&&!JToken.DeepEquals(recordType.Value,roundTrip["$type"]))
                throw new InvalidDataException("Stored holon extension type changed during canonical restoration.");
            if(values.Properties().Any(property=>roundTrip.Property(property.Name)==null))
                throw new InvalidDataException("Stored holon extension contains unknown or nonpersistent fields.");
            // Keep the relational codecs and physical observation authoritative.
            restored.MetaData=mapped.MetaData;restored.ProviderUniqueStorageKey=mapped.ProviderUniqueStorageKey;
            CosmicConcurrency.SetProviderRevisionId(restored,ProviderType.SQLLiteDBOASIS,model.ProviderRevisionId);
            restored.InstanceSavedOnProviderType=new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
            restored.IsNewHolon=false;
            return restored;
        }
        catch(JsonException cause){throw new InvalidDataException("Stored holon extension is invalid JSON.",cause);}
    }
}
