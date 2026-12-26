using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

public partial class PostgreSQLOASIS : IOASISBatchHolonReader
{
    // The same rows LoadHolon (by id, deleted ones with their mark) and LoadHolonsForParent (type, not deleted) return.
    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByIdsAsync(IReadOnlyCollection<Guid> ids)
        => ReadHolonBatchAsync("id", ids, HolonType.All);

    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentsAsync(IReadOnlyCollection<Guid> parentIds, HolonType type)
        => ReadHolonBatchAsync("parent_holon_id", parentIds, type);

    private async Task<OASISResult<IEnumerable<IHolon>>> ReadHolonBatchAsync(string column, IReadOnlyCollection<Guid> keys, HolonType type)
    {
        var result = new OASISResult<IEnumerable<IHolon>>();
        try
        {
            var rows = new List<IHolon>();
            await using var connection = CreateConnection();
            await connection.OpenAsync();
            // column is one of the two constants above, never caller input.
            await using var command = new NpgsqlCommand(
                "SELECT id,data_json FROM oasis_holons WHERE " + (column == "id" ? "" : "is_deleted=FALSE AND ") + column + "=ANY(@keys)", connection);
            command.Parameters.AddWithValue("keys", keys.ToArray());
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var row = await ReadKeyedStoredRecordAsync<Holon>(reader.GetGuid(0), reader.GetString(1), 0);
                if (row == null || type != HolonType.All && row.HolonType != type) continue;
                var copy = StoredRecordJson.DeserializeStored<Holon>(StoredRecordJson.Serialize(row));
                copy.Children = new List<IHolon>();
                rows.Add(copy);
            }
            result.Result = rows;
            result.IsLoaded = true;
            result.LoadedCount = rows.Count;
        }
        catch (Exception cause)
        {
            OASISErrorHandling.HandleError(ref result, "PostgreSQL holon batch read failed.", cause);
        }
        return result;
    }
}
