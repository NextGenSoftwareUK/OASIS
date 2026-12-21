using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS;

/// <summary>
/// Optional FT.SEARCH acceleration for engines with JSON + search (Dragonfly, Valkey with valkey-search, Redis Stack).
/// Canonical records stay encrypted and authoritative. Only PUBLIC, non-deleted holons are mirrored, in plaintext, as
/// RedisJSON under <c>oasis-search/{KeyPrefix}holon/{id:N}</c>; the mirror is removed in the same write path when a holon
/// is made private, deleted or tombstoned (a failed removal fails the write). FT.SEARCH only selects ids: every id is
/// re-read from the encrypted record and dropped unless that record is still public, undeleted and authorized.
/// </summary>
public partial class RedisOASIS
{
    private RediSearchEngineFeatures? _search;
    private string SearchPrefix => "oasis-search/" + KeyPrefix;
    private string SearchIndex => "oasis-search-idx/" + KeyPrefix;
    private string SearchMirrorKey(Guid id) => SearchPrefix + "holon/" + id.ToString("N");
    private string SearchMarkerKey => SearchPrefix + "backfilled";

    /// <summary>Opt in to the public-holon search mirror. Call before activation; needs a connection string constructor.</summary>
    public RedisOASIS UseSearchMirror(RediSearchEngineFeatures engine)
    {
        if (_owner == null) throw new InvalidOperationException("The search mirror needs the provider's own Redis connection.");
        _search = engine;
        return this;
    }

    private static string MirrorJson(IHolon holon)
    {
        using var buffer = new System.IO.MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            var indexable = RediSearchCqlCompiler.IsIndexable(holon.Name ?? "x") || string.IsNullOrEmpty(holon.Name);
            var tags = new List<string>();
            if (holon.MetaData != null)
                foreach (var pair in holon.MetaData)
                {
                    var value = pair.Value is JsonElement element ? element : JsonSerializer.SerializeToElement(pair.Value);
                    string? tag = value.ValueKind switch
                    {
                        JsonValueKind.String => RediSearchCqlCompiler.IsIndexable(value.GetString()) ? RediSearchCqlCompiler.MetadataTag(pair.Key, 's', value.GetString()!) : null,
                        JsonValueKind.True => RediSearchCqlCompiler.MetadataTag(pair.Key, 'b', "true"),
                        JsonValueKind.False => RediSearchCqlCompiler.MetadataTag(pair.Key, 'b', "false"),
                        JsonValueKind.Number when value.TryGetInt64(out var number) && value.GetRawText().IndexOfAny(new[] { '.', 'e', 'E' }) < 0
                            => RediSearchCqlCompiler.MetadataTag(pair.Key, 'l', number.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                        JsonValueKind.Number => null, // doubles never match a long predicate
                        _ => null
                    };
                    if (tag == null) { if (value.ValueKind == JsonValueKind.String) indexable = false; continue; }
                    if (!RediSearchCqlCompiler.IsIndexable(tag)) { indexable = false; continue; }
                    tags.Add(tag);
                }
            json.WriteStartObject();
            json.WriteString("q", indexable ? "1" : "0");
            json.WriteString("id", holon.Id.ToString("N"));
            if (!string.IsNullOrEmpty(holon.Name) && RediSearchCqlCompiler.IsIndexable(holon.Name)) json.WriteString("n", holon.Name);
            // One separator-joined string: multi-valued JSON arrays are not indexable on every engine (valkey-search).
            if (tags.Count > 0) json.WriteString("m", string.Join(RediSearchCqlCompiler.Separator, tags));
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Mirror a public holon or remove its mirror; throws when the mirror cannot be made to match.</summary>
    protected override async Task SyncSearchMirrorAsync(IHolon canonical, bool removed = false)
    {
        if (_search == null) return;
        var database = await _owner!.DatabaseAsync().ConfigureAwait(false);
        if (!removed && canonical.IsPublic && !canonical.IsDeleted)
            await database.ExecuteAsync("JSON.SET", SearchMirrorKey(canonical.Id), "$", MirrorJson(canonical)).ConfigureAwait(false);
        else
            await database.KeyDeleteAsync(SearchMirrorKey(canonical.Id)).ConfigureAwait(false);
    }

    /// <summary>Create the index if missing and mirror every existing public holon once (additive; existing keys untouched).</summary>
    private async Task EnsureSearchAsync()
    {
        var database = await _owner!.DatabaseAsync().ConfigureAwait(false);
        try { await database.ExecuteAsync("FT.INFO", SearchIndex).ConfigureAwait(false); }
        catch (RedisServerException info) when (info.Message.Contains("nknown", StringComparison.Ordinal) || info.Message.Contains("o such index", StringComparison.OrdinalIgnoreCase) || info.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            var separator = RediSearchCqlCompiler.Separator.ToString();
            await database.ExecuteAsync("FT.CREATE", SearchIndex, "ON", "JSON", "PREFIX", "1", SearchPrefix + "holon/", "SCHEMA",
                "$.q", "AS", "q", "TAG", "$.id", "AS", "id", "TAG", "CASESENSITIVE",
                "$.n", "AS", "n", "TAG", "CASESENSITIVE", "SEPARATOR", separator,
                "$.m", "AS", "m", "TAG", "CASESENSITIVE", "SEPARATOR", separator).ConfigureAwait(false);
        }
        if (await database.KeyExistsAsync(SearchMarkerKey).ConfigureAwait(false)) return;
        foreach (var key in await Backend.ListKeysAsync(KeyPrefix + "holon/").ConfigureAwait(false))
        {
            var json = await Backend.GetAsync(key).ConfigureAwait(false);
            var row = json == null ? null : OasisJson.DeserializeStored<API.Core.Holons.Holon>(json);
            if (row != null) await SyncSearchMirrorAsync(row).ConfigureAwait(false);
        }
        await database.StringSetAsync(SearchMarkerKey, "1").ConfigureAwait(false);
    }

    /// <summary>Ids selected by FT.SEARCH, or null when the plan does not use the mirror.</summary>
    private async Task<OASISResult<IReadOnlyList<Guid>>> SearchIdsAsync<T>(CosmicQuery<T> query, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<Guid>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        var statement = RediSearchCqlCompiler.Compile(query, QueryProviderType, _search!.Value);
        if (statement.IsError) return Error(statement.ErrorCode, statement.Message);
        if (statement.Result.MatchesNothing) return new(Array.Empty<Guid>());
        var database = await _owner!.DatabaseAsync().ConfigureAwait(false);
        var unusable = (RedisResult[])await database.ExecuteAsync("FT.SEARCH", SearchIndex, "@q:{0}", "NOCONTENT", "LIMIT", "0", "0").ConfigureAwait(false);
        if ((long)unusable[0] > 0)
            return Error("CQL_QUERY_UNSUPPORTED_DATA", "Some public holons have values the search mirror cannot represent exactly; refusing an approximate answer.");
        cancellationToken.ThrowIfCancellationRequested();
        var reply = (RedisResult[])await database.ExecuteAsync("FT.SEARCH", SearchIndex, statement.Result.Query, "NOCONTENT", "LIMIT", "0", "10000").ConfigureAwait(false);
        if ((long)reply[0] > 10000) return Error("CQL_QUERY_LIMIT", "More than 10,000 public holons match; narrow the query.");
        var ids = new List<Guid>();
        foreach (var key in reply.Skip(1))
            ids.Add(Guid.ParseExact(((string)key!)[(SearchPrefix + "holon/").Length..], "N"));
        return new(ids);
    }
}
