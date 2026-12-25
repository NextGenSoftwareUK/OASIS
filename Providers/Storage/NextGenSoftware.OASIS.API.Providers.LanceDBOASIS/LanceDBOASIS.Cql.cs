using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

public partial class LanceDBOASIS : ICosmicQueryStorageProvider
{
    public static LanceDBOASIS ForOwnedSandboxQueries()
        => new OwnedSandboxReadSource();

    private sealed class OwnedSandboxReadSource() :
        LanceDBOASIS(new LanceSdkKeyValueBackend("/run/oasis-lance", readOnly: true)), ICosmicReadOnlyQueryActivation
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                await Backend.VerifyAsync(cancellationToken);
                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false)
                {
                    IsError = true,
                    ErrorCount = 1,
                    Exception = error,
                    ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned LanceDB dataset could not be opened for queries."
                };
            }
        }
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.LanceDBOASIS;
    public CosmicQueryCapabilities QueryCapabilities => LanceDBCqlCompiler.Capabilities;

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit LanceDB target required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "Result budget must be between1and10,000.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            var selected = LanceDBCqlCompiler.Compile(plan.Query, QueryProviderType);
            string? contentFilter = null;
            if (selected.IsError)
            {
                var content = LanceDBCqlCompiler.CompileFilter(plan.Query, QueryProviderType);
                if (content.IsError) return Error(content.ErrorCode, content.Message);
                var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
                if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
                selected = LanceDBCqlCompiler.Compile(scope.Result, QueryProviderType);
                if (selected.IsError) return Error(selected.ErrorCode, selected.Message);
                contentFilter = content.Result;
            }
            if (IsVersionControlEnabled)
                return Error("CQL_CAPABILITY_UNSUPPORTED", "The LanceDB CQL point-read contract selects current records.");
            if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the explicit LanceDB store before querying.");

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            var rows = new Dictionary<Guid, IHolon>();
            long bytes = 0;
            // Content queries read the admitted records and their content rows from one table version.
            IReadOnlyDictionary<string, string>? stored = null;
            if (contentFilter != null && selected.Result.Count != 0)
            {
                var keys = selected.Result.Select(id => RecordKey("holon", id)).ToArray();
                var lookup = keys.Concat(keys.Select(LanceDbContent.Key)).Select(key => "'" + key + "'");
                stored = await ((ILanceContentBackend)Backend).ScanAsync(
                    "key IN (" + string.Join(",", lookup) + ")", keys.Length * 2, deadline.Token);
            }
            var verified = new Dictionary<string, (Guid Id, string Content)>(StringComparer.Ordinal);
            // The same canonical keys/codec as ordinary storage; identity predicates are native point reads.
            foreach (var id in selected.Result)
            {
                var recordKey = RecordKey("holon", id);
                var value = contentFilter == null ? await Backend.GetAsync(recordKey, deadline.Token)
                    : stored!.TryGetValue(recordKey, out var record) ? record : null;
                if (value == null) continue;
                bytes += Encoding.UTF8.GetByteCount(value);
                if (bytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "LanceDB result exceeds the complete-page byte budget.");
                var row = OasisJson.DeserializeStored<IHolon>(value);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("LanceDB payload differs from admitted identity or read authority.");
                if (row.IsDeleted) continue;
                row.Children = Array.Empty<IHolon>();
                rows.Add(id, row);
                if (contentFilter == null) continue;
                // A record without current content would be silently missed: refuse instead.
                var contentKey = LanceDbContent.Key(recordKey);
                if (!stored!.TryGetValue(contentKey, out var current) || !LanceDbContent.IsCurrent(current, value))
                    return Error("CQL_CONTENT_INDEX_INCOMPLETE",
                        "Content queries need every authorized holon saved since LanceDB content rows were added (and within their size limit).");
                verified.Add(contentKey, (id, current));
            }
            if (contentFilter != null && verified.Count != 0)
            {
                var scope = string.Join(",", verified.Keys.Select(key => "'" + key + "'"));
                var matched = await ((ILanceContentBackend)Backend).ScanAsync(
                    "key IN (" + scope + ") AND (" + contentFilter + ")", verified.Count, deadline.Token);
                var admitted = new Dictionary<Guid, IHolon>();
                foreach (var match in matched)
                {
                    if (!verified.TryGetValue(match.Key, out var expected) || match.Value != expected.Content)
                        throw new InvalidDataException("LanceDB content changed or escaped the admitted keys during the query.");
                    admitted.Add(expected.Id, rows[expected.Id]);
                }
                rows = admitted;
            }
            var page = selected.Result.Where(rows.ContainsKey).Select(id => rows[id])
                .Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
            deadline.Token.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException cause)
        { return Error("CQL_QUERY_CANCELLED", "LanceDB query cancelled or exceeded its deadline; no partial rows published.", cause); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native LanceDB query failed; no partial rows published.", cause); }
    }
}
