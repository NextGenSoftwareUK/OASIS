using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ZillizOASIS;

/// <summary>Native CQL: one Milvus JSON filter over doc_json for the authorized catalogue, then decode, key check,
/// authorization, tombstone filter, ordering and paging in this process. Collections without doc_json stay identity-only.</summary>
public partial class ZillizOASIS : ICosmicQueryStorageProvider
{
    public virtual ProviderType QueryProviderType => Core.Enums.ProviderType.ZillizOASIS;
    public virtual CosmicQueryCapabilities QueryCapabilities => _hasJsonDocument ? ZillizFilterCqlCompiler.Capabilities : BoundedIdentityCqlCompiler.Capabilities;

    public virtual async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (!_hasJsonDocument) return Error("CQL_CAPABILITY_UNSUPPORTED", "The holon collection has no doc_json field; only identity lookups are available.");
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit Zilliz target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var catalogue = BoundedIdentityCqlCompiler.Compile(CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess).Result, QueryProviderType, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            var filter = ZillizFilterCqlCompiler.Compile(plan.Query, QueryProviderType, catalogue.Result);
            if (filter.IsError) return Error(filter.ErrorCode, filter.Message);
            if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the configured Zilliz provider before querying.");
            var rows = new List<IHolon>();
            var payloadBytes = 0;
            for (var offset = 0; ; offset += 1000)
            {
                if (offset >= 10000) return Error("CQL_QUERY_LIMIT", "More than 10,000 rows match.");
                using var response = await _http.PostAsync($"{_baseUrl}/v2/vectordb/entities/query",
                    Json(new { collectionName = CollHolons, filter = filter.Result, outputFields = new[] { "id", "doc" }, consistencyLevel = "Strong", limit = 1000, offset }), cancellationToken).ConfigureAwait(false);
                var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) throw new HttpRequestException($"Milvus query returned {(int)response.StatusCode}: {text}");
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.GetProperty("code").GetInt32() != 0) throw new InvalidDataException("Milvus rejected the filter: " + text);
                var data = document.RootElement.GetProperty("data");
                foreach (var entity in data.EnumerateArray())
                {
                    var json = entity.GetProperty("doc").GetString() ?? string.Empty;
                    payloadBytes = checked(payloadBytes + Encoding.UTF8.GetByteCount(json));
                    if (payloadBytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                    var row = JsonSerializer.Deserialize<Holon>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (row == null || row.Id == Guid.Empty || entity.GetProperty("id").GetString() != row.Id.ToString() || !plan.Query.ReadAccess.CanRead(row))
                        throw new InvalidDataException("Native Zilliz columns differ from the authorized canonical record.");
                    if (row.IsDeleted) continue;
                    row.Children = Array.Empty<IHolon>();
                    rows.Add(row);
                }
                if (data.GetArrayLength() < 1000) break;
            }
            IEnumerable<IHolon> ordered = rows;
            if (plan.Query.Orderings.Count > 0)
            {
                IOrderedEnumerable<IHolon> sorted = null;
                foreach (var ordering in plan.Query.Orderings)
                {
                    var field = ordering.Path.Segments.Single();
                    Func<IHolon, string> key = field == "Id" ? h => h.Id.ToString("D") : field == "Name" ? h => h.Name ?? "" : h => h.Description ?? "";
                    sorted = sorted == null
                        ? (ordering.Descending ? rows.OrderByDescending(key, StringComparer.Ordinal) : rows.OrderBy(key, StringComparer.Ordinal))
                        : (ordering.Descending ? sorted.ThenByDescending(key, StringComparer.Ordinal) : sorted.ThenBy(key, StringComparer.Ordinal));
                }
                ordered = sorted.ThenBy(h => h.Id.ToString("D"), StringComparer.Ordinal);
            }
            var page = ordered.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults) return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "Zilliz query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native Zilliz query failed; no partial result published.", cause); }
    }
}
