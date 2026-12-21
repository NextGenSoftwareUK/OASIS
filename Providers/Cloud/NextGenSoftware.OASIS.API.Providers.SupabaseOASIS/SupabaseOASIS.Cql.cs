using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS;

public partial class SupabaseOASIS : ICosmicQueryStorageProvider, ICosmicReadOnlyQueryActivation
{
    private readonly Guid _publicQueryProbeId;

    protected SupabaseOASIS(string origin, string gatewayKey, string readerToken, HttpClient client, Guid probeId)
        : this(origin, gatewayKey, client, "/rest/v1", readerToken)
    {
        if (probeId == Guid.Empty)
            throw new ArgumentException("An existing public teaching probe is required.", nameof(probeId));
        _publicQueryProbeId = probeId;
    }

    public static SupabaseOASIS CreatePublicQueryProvider(string origin, string gatewayKey, string readerToken,
        HttpClient client, Guid probeId) => new(origin, gatewayKey, readerToken, client, probeId);

    public Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
        => VerifyPublicQueryProbeAsync(_publicQueryProbeId, cancellationToken);

    public ProviderType QueryProviderType => ProviderType.Value;
    private static readonly CosmicQueryCapabilities UnsupportedAlias = new(CosmicQueryFeatures.None,
        Array.Empty<CosmicQueryFieldCapability>());
    // Breadth (comparisons, string operators, NOT, metadata, ordering) is advertised only after activation proved the
    // additive Migrations/001_cql_breadth.sql columns exist; an unmigrated table keeps its identity-only behaviour.
    private bool _cqlBreadthAvailable;

    public CosmicQueryCapabilities QueryCapabilities => QueryProviderType == Core.Enums.ProviderType.SupabaseOASIS
        ? (_cqlBreadthAvailable ? SupabaseNativeCqlCompiler.Capabilities : BoundedIdentityCqlCompiler.Capabilities) : UnsupportedAlias;

    private async Task<bool> ProbeCqlBreadthColumnsAsync()
    {
        using var request = CreatePostgrestRequest(HttpMethod.Get, "oasis_holons?select=cql_name,cql_description,cql_doc&limit=0");
        using var response = await _http.SendAsync(request).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) return true;
        // PostgREST answers 400 (undefined column) for an unmigrated table; anything else is a real failure.
        if (response.StatusCode == System.Net.HttpStatusCode.BadRequest) return false;
        response.EnsureSuccessStatusCode();
        return false;
    }

    private static string QueryFilter(IEnumerable<Guid> ids) =>
        "id=in.(" + string.Join(",", ids.Select(id => id.ToString("D")))
            + ")&is_deleted=eq.false";

    protected async Task<OASISResult<bool>> VerifyPublicQueryProbeAsync(Guid id, CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (id == Guid.Empty || QueryProviderType != Core.Enums.ProviderType.SupabaseOASIS)
                throw new InvalidOperationException("An explicit Supabase teaching probe is required.");
            var native = await ReadCompleteHolonRows(QueryFilter(new[] { id }), cancellationToken);
            var row = native.Count == 1 ? ParseHolon(native[0]) : null;
            if (row == null || row.Id != id || !row.IsPublic)
                throw new InvalidDataException("Supabase did not return one exact public teaching record.");
            cancellationToken.ThrowIfCancellationRequested();
            IsProviderActivated = true;
            return new(true);
        }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1,
                ErrorCode = cause is OperationCanceledException && cancellationToken.IsCancellationRequested
                    ? "CQL_QUERY_CANCELLED" : "CQL_QUERY_SOURCE_UNAVAILABLE",
                Message = "Supabase did not verify its public teaching record.", Exception = cause };
        }
    }

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit Supabase target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var nativeSelection = _cqlBreadthAvailable ? SupabaseNativeCqlCompiler.Compile(plan.Query, QueryProviderType) : null;
            var selection = nativeSelection == null ? SupabaseCqlCompiler.Compile(plan.Query, QueryProviderType) : null;
            if (selection != null && selection.IsError) return Error(selection.ErrorCode, selection.Message);
            if (nativeSelection != null && nativeSelection.IsError) return Error(nativeSelection.ErrorCode, nativeSelection.Message);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured Supabase provider before querying.");
            var rows = new List<IHolon>();
            var ids = (nativeSelection != null ? nativeSelection.Result.Ids : selection!.Result).ToHashSet();
            if (ids.Count > 0 && nativeSelection != null)
            {
                // Native filters and ordering run in PostgREST over the authorized catalogue.
                var found = await ReadCompleteHolonRows(nativeSelection.Result.Filter, cancellationToken, nativeSelection.Result.Order);
                if (found.Count > ids.Count) throw new InvalidDataException("Supabase exceeded the admitted selection.");
                var seenNative = new HashSet<Guid>();
                foreach (var record in found)
                {
                    var row = ParseHolon(record);
                    if (row == null || !ids.Contains(row.Id) || !seenNative.Add(row.Id) || !plan.Query.ReadAccess.CanRead(row))
                        throw new InvalidDataException("Supabase returned an unauthorized, deleted or duplicate native row.");
                    row.Children = Array.Empty<IHolon>();
                    rows.Add(row);
                }
            }
            else if (ids.Count > 0)
            {
                // Native primary-key selection, not a whole-table managed filter.
                var native = await ReadCompleteHolonRows(QueryFilter(selection!.Result), cancellationToken);
                if (native.Count > ids.Count) throw new InvalidDataException("Supabase exceeded the admitted selection.");
                var seen = new HashSet<Guid>();
                string? previous = null;
                foreach (var record in native)
                {
                    var row = ParseHolon(record);
                    if (row == null || !ids.Contains(row.Id) || !seen.Add(row.Id) || !plan.Query.ReadAccess.CanRead(row)
                        || previous != null && StringComparer.Ordinal.Compare(previous, record.id) >= 0)
                        throw new InvalidDataException("Supabase returned an unauthorized, deleted, duplicate or unordered native row.");
                    previous = record.id;
                    row.Children = Array.Empty<IHolon>();
                    rows.Add(row);
                }
            }
            // Native selection is complete and bounded before paging; missing
            // and tombstoned rows never consume a requested page position.
            var result = rows.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (result.Length > maximumResults)
                return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly(result)) { IsLoaded = true, LoadedCount = result.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "Supabase query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native Supabase query failed; no partial result published.", cause); }
    }
}

public static class SupabaseCqlCompiler
{
    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority) where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.SupabaseOASIS);
}
