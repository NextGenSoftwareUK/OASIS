using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.GoldskyOASIS;

/// <summary>
/// Entities of one public Goldsky subgraph (<c>https://api.goldsky.com/api/public/...</c>), one record per entity id.
/// The caller names the entity and the fields to publish.
/// </summary>
public sealed class GoldskyPublicSubgraphSource : PublicRecordQuerySource
{
    internal static readonly Regex Name = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,63}$");
    internal static readonly Regex Id = new Regex("^[A-Za-z0-9_-]{1,128}$");
    private readonly Uri endpoint;
    private readonly string entity;
    private readonly string[] fields;

    public GoldskyPublicSubgraphSource(Guid sourceOwner, Uri endpoint, string entity, IEnumerable<string> fields,
        IEnumerable<string> ids, HttpMessageHandler handler = null)
        : base(PType.GoldskyOASIS, sourceOwner, "goldsky-" + entity, ids, handler)
    {
        if (endpoint == null || endpoint.Scheme != Uri.UriSchemeHttps || endpoint.Host != "api.goldsky.com" ||
            !endpoint.AbsolutePath.StartsWith("/api/public/", StringComparison.Ordinal))
            throw new ArgumentException("A public https://api.goldsky.com/api/public/ subgraph endpoint is required.", nameof(endpoint));
        this.endpoint = endpoint;
        this.entity = entity;
        this.fields = fields?.Take(33).ToArray() ?? Array.Empty<string>();
        if (entity == null || !Name.IsMatch(entity) || this.fields.Length is < 1 or > 32 || this.fields.Any(field => field == null || !Name.IsMatch(field)))
            throw new ArgumentException("A GraphQL entity name and 1 to 32 field names are required.", nameof(entity));
    }

    protected override async Task<IReadOnlyDictionary<string, object>> ReadRecordAsync(string id, CancellationToken cancellationToken)
    {
        using var document = await SendJsonAsync(CreateEntityRequest(endpoint, entity, fields, id), cancellationToken);
        var row = ReadEntity(document.RootElement, entity, id);
        var record = new Dictionary<string, object> { ["GoldskyEntityId"] = id };
        foreach (var field in fields) record[field] = row.GetProperty(field).ToString();
        return record;
    }

    internal static HttpRequestMessage CreateEntityRequest(Uri endpoint, string entity, string[] fields, string id)
    {
        if (!Id.IsMatch(id))
            throw new ArgumentException("An entity id of letters, digits, '-' or '_' is required.");

        var query = "{" + entity + "(id:\""+id+"\"){id " + string.Join(" ", fields) + "}}";
        return new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { query }), Encoding.UTF8, "application/json")
        };
    }

    internal static JsonElement ReadEntity(JsonElement root, string entity, string id)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            (root.TryGetProperty("errors", out var errors) &&
                (errors.ValueKind != JsonValueKind.Array || errors.GetArrayLength() != 0)) ||
            !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty(entity, out var row) || row.ValueKind != JsonValueKind.Object ||
            !row.TryGetProperty("id", out var identity) || identity.ValueKind != JsonValueKind.String ||
            !string.Equals(identity.GetString(), id, StringComparison.Ordinal))
            throw new InvalidDataException("Goldsky did not return the requested " + entity + ".");

        return row;
    }
}
