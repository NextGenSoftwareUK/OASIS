using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS;

public partial class QdrantOASIS
{
    protected virtual Task<ulong> PersistHolonAsync(Guid id, Guid parentId, int type, bool deleted, string json)
        => UpsertHolonPointAsync(id.ToString("D"), parentId.ToString("D"), type, deleted, json);

    // Every holon point write goes through here so the CQL content fields never lag behind data_json.
    private Task<ulong> UpsertHolonPointAsync(string id, string parentId, int type, bool deleted, string json)
    {
        var payload = new Dictionary<string, object?> {
            ["parent_holon_id"] = parentId, ["holon_type"] = type,
            ["is_deleted"] = deleted, ["data_json"] = json };
        foreach (var field in QdrantCqlCompiler.ContentPayload(json)) payload[field.Key] = field.Value;
        return UpsertPointAsync("oasis_holons", id, payload);
    }
}
