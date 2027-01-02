using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MarqoOASIS;

/// <summary>Native CQL breadth: one Marqo SQL SELECT over the latest row per catalogue key (JSON typing via JSON_QUERY),
/// then decode, key check, authorization, soft-delete filter, ordering and paging in this process.</summary>
public partial class MarqoOASIS
{
    public virtual ProviderType QueryProviderType => ProviderType.Value;
    public virtual CosmicQueryCapabilities QueryCapabilities => MarqoFilterCqlCompiler.Capabilities;

    public virtual async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit Marqo target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var backend = (MarqoKeyValueBackend)Backend;
            var filter = MarqoFilterCqlCompiler.Compile(plan.Query, QueryProviderType);
            if (filter.IsError) return Error(filter.ErrorCode, filter.Message);
            var catalogue = BoundedIdentityCqlCompiler.Compile(CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess).Result, QueryProviderType, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the configured Marqo provider before querying.");
            if ((await backend.SearchRecordsAsync("h:1 AND q:0", true, cancellationToken).ConfigureAwait(false)).Count > 0)
                return Error("CQL_QUERY_UNSUPPORTED_DATA", "Stored data holds values Marqo cannot filter exactly.");
            var allowed = catalogue.Result.Select(id => RecordKey("holon", id)).ToHashSet(StringComparer.Ordinal);
            var rows = new List<IHolon>();
            var payloadBytes = 0;
            foreach (var (key, json) in await backend.SearchRecordsAsync(filter.Result, false, cancellationToken).ConfigureAwait(false))
            {
                if (!allowed.Contains(key)) continue;
                payloadBytes = checked(payloadBytes + Encoding.UTF8.GetByteCount(json));
                if (payloadBytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                var row = OasisJson.DeserializeStored<Holon>(json);
                if (row == null || row.Id == Guid.Empty || key != RecordKey("holon", row.Id) || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("Native Marqo columns differ from the authorized canonical record.");
                if (row.IsDeleted) continue;
                row.Children = Array.Empty<IHolon>();
                rows.Add(row);
                if (rows.Count > 10000) return Error("CQL_QUERY_LIMIT", "More than 10,000 rows match.");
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
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "Marqo query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native Marqo query failed; no partial result published.", cause); }
    }
}
