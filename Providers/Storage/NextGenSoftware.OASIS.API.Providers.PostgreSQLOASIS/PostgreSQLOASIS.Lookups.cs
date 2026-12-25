#nullable disable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.UnitTests")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests")]

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

// Current-version (version 0) identity and parent lookups filter in SQL, on the indexes created with the tables.
// Historical versions live inside data_json, where those columns do not describe them, so they read the collection.
public partial class PostgreSQLOASIS
{
    // The expression the identity indexes are built on; queries must use exactly this form to use them.
    private const string IdentityExpression = "lower(btrim({0}, E' \\t\\r\\n'))";

    /// <summary>Avatars that can match a username or email. The caller applies the exact identity rule.</summary>
    protected virtual async Task<OASISResult<IEnumerable<IAvatar>>> LoadAvatarIdentityCandidatesAsync(bool byEmail, string value, int version)
    {
        if (version != 0) return await LoadAllAvatarsAsync(version);
        var rows = new List<IAvatar>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var command = IdentityCommand(connection, null, "oasis_avatars", byEmail, value, " AND is_deleted=FALSE");
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = await ReadVisibleAvatarRecordAsync<Avatar>(reader.GetGuid(0), reader.GetString(1), 0);
            if (row != null) rows.Add(row);
        }
        return new OASISResult<IEnumerable<IAvatar>> { Result = rows, IsLoaded = true, LoadedCount = rows.Count };
    }

    /// <summary>Avatar details that can match a username or email. The caller applies the exact identity rule.</summary>
    protected virtual async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAvatarDetailIdentityCandidatesAsync(bool byEmail, string value, int version)
    {
        if (version != 0) return await LoadAllAvatarDetailsAsync(version);
        var rows = new List<IAvatarDetail>();
        await using var connection = CreateConnection();
        await connection.OpenAsync();
        await using var command = IdentityCommand(connection, null, "oasis_avatar_details", byEmail, value, string.Empty);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = await ReadVisibleAvatarRecordAsync<AvatarDetail>(reader.GetGuid(0), reader.GetString(1), 0);
            if (row != null) rows.Add(row);
        }
        return new OASISResult<IEnumerable<IAvatarDetail>> { Result = rows, IsLoaded = true, LoadedCount = rows.Count };
    }

    private static NpgsqlCommand IdentityCommand(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string table, bool byEmail, string value, string condition)
    {
        var column = string.Format(IdentityExpression, byEmail ? "email" : "username");
        var command = new NpgsqlCommand($"SELECT id,data_json FROM {table} WHERE {column}=lower(@value){condition}", connection, transaction);
        command.Parameters.AddWithValue("value", value.Trim());
        return command;
    }

    /// <summary>
    /// The SQL condition that selects the rows that can match a metadata filter. It never excludes a match: a string value
    /// must equal the requested one (date-like strings are kept, as their text form changes when read), any other JSON
    /// type is kept, and a row whose text jsonb cannot hold is kept. The caller applies the exact matching rule.
    /// </summary>
    internal static (string Condition, List<KeyValuePair<string, string>> Parameters) MetadataCondition(
        IReadOnlyDictionary<string, string> pairs, MetaKeyValuePairMatchMode mode)
    {
        var parameters = new List<KeyValuePair<string, string>>();
        var conditions = new List<string>();
        foreach (var pair in pairs)
        {
            var index = conditions.Count;
            var element = $"((data_json::jsonb)->'MetaData'->@key{index})";
            var text = $"({element}#>>'{{}}')";
            conditions.Add($"(jsonb_typeof({element})<>'string' OR {text}=@value{index} OR {text} ~ '^[0-9]{{4}}-[0-9]{{2}}-[0-9]{{2}}T')");
            parameters.Add(new KeyValuePair<string, string>($"key{index}", pair.Key));
            parameters.Add(new KeyValuePair<string, string>($"value{index}", pair.Value ?? string.Empty));
        }
        var joined = string.Join(mode == MetaKeyValuePairMatchMode.All ? " AND " : " OR ", conditions);
        // CASE keeps the jsonb cast from running on text it rejects (an escaped NUL).
        return ($@"CASE WHEN strpos(data_json,'\u0000')>0 THEN TRUE ELSE COALESCE({joined},FALSE) END", parameters);
    }

    /// <summary>
    /// The same candidate rows as <see cref="MetadataCondition"/>, expressed over the token index.
    /// </summary>
    internal static (string Condition, List<KeyValuePair<string, string>> Parameters) MetadataTokenCondition(
        IReadOnlyDictionary<string, string> pairs, MetaKeyValuePairMatchMode mode)
    {
        const string tokens = "oasis_metadata_tokens_v1(data_json)";
        var parameters = new List<KeyValuePair<string, string>>();
        var candidates = new List<string>();
        foreach (var pair in pairs)
        {
            var index = candidates.Count;
            candidates.Add($"md5(jsonb_build_array(@key{index}::text,@value{index}::text)::text),md5(jsonb_build_array(@key{index}::text)::text)");
            parameters.Add(new KeyValuePair<string, string>($"key{index}", pair.Key));
            parameters.Add(new KeyValuePair<string, string>($"value{index}", pair.Value ?? string.Empty));
        }
        var matches = mode == MetaKeyValuePairMatchMode.All
            ? string.Join(" AND ", candidates.ConvertAll(entry => $"{tokens} && ARRAY[{entry}]"))
            : $"{tokens} && ARRAY[{string.Join(",", candidates)}]";
        return ($"({tokens} @> ARRAY['*'] OR ({matches}))", parameters);
    }

    /// <summary>Live holon rows that can match the metadata filter, with their descendants when children are wanted.</summary>
    private async Task<List<IHolon>> ReadMetadataRowsAsync(IReadOnlyDictionary<string, string> pairs,
        MetaKeyValuePairMatchMode mode, bool descendants)
    {
        var (condition, parameters) = SupportsMetadataTokenIndex
            ? MetadataTokenCondition(pairs, mode)
            : MetadataCondition(pairs, mode);
        var seed = $"SELECT id,data_json FROM oasis_holons WHERE is_deleted=FALSE AND {condition}";
        var sql = descendants
            ? $@"WITH RECURSIVE tree AS (
    {seed}
    UNION
    SELECT child.id,child.data_json FROM oasis_holons child JOIN tree ON child.parent_holon_id=tree.id WHERE child.is_deleted=FALSE)
SELECT id,data_json FROM tree"
            : seed;
        return await ReadHolonRowsAsync(0, sql, command =>
        {
            foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Key, parameter.Value);
        });
    }

    /// <summary>Live holon rows under a parent: its direct children, or all its descendants.</summary>
    private async Task<List<IHolon>> ReadChildRowsAsync(Guid parentId, bool descendants)
    {
        var parent = parentId == Guid.Empty ? "parent_holon_id IS NULL" : "parent_holon_id=@parent";
        var sql = descendants
            ? $@"WITH RECURSIVE tree AS (
    SELECT id,data_json FROM oasis_holons WHERE is_deleted=FALSE AND {parent}
    UNION
    SELECT child.id,child.data_json FROM oasis_holons child JOIN tree ON child.parent_holon_id=tree.id WHERE child.is_deleted=FALSE)
SELECT id,data_json FROM tree"
            : $"SELECT id,data_json FROM oasis_holons WHERE is_deleted=FALSE AND {parent}";
        return await ReadHolonRowsAsync(0, sql, command =>
        {
            if (parentId != Guid.Empty) command.Parameters.AddWithValue("parent", parentId);
        });
    }
}
