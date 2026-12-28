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

public partial class LanceDBOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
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
            if (selected.IsError) return Error(selected.ErrorCode, selected.Message);
            if (IsVersionControlEnabled)
                return Error("CQL_CAPABILITY_UNSUPPORTED", "The LanceDB CQL point-read contract selects current records.");
            if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the explicit LanceDB store before querying.");

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            var rows = new Dictionary<Guid, IHolon>();
            long bytes = 0;
            // The same canonical keys/codec as ordinary storage; every predicate is a native point read.
            foreach (var id in selected.Result)
            {
                var value = await Backend.GetAsync(RecordKey("holon", id), deadline.Token);
                if (value == null) continue;
                bytes += Encoding.UTF8.GetByteCount(value);
                if (bytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "LanceDB result exceeds the complete-page byte budget.");
                var row = OasisJson.DeserializeStored<IHolon>(value);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("LanceDB payload differs from admitted identity or read authority.");
                if (row.IsDeleted) continue;
                row.Children = Array.Empty<IHolon>();
                rows.Add(id, row);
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
