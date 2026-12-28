using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Raven.Client.Documents.Session;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS;

public partial class RavenDBOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public static RavenDBOASIS ForOwnedSandboxQueries(X509Certificate2 reader, Guid probeId)
        => new OwnedSandboxReadSource(reader, probeId);

    private sealed class OwnedSandboxReadSource(X509Certificate2 reader, Guid probeId)
        : RavenDBOASIS(new[] { "https://ravendb:8080" }, "oasis", reader), ICosmicReadOnlyQueryActivation
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                using var session = GetStore().OpenAsyncSession(new SessionOptions { NoTracking = true, NoCaching = true });
                var key = $"OasisHolons/{probeId:D}";
                var record = await session.LoadAsync<HolonDoc>(key, cancellationToken);
                if (record?.Id != key || record.IsDeleted || record.DataJson == null)
                    throw new InvalidOperationException("The owned RavenDB probe record could not be read.");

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
                    Message = "The owned RavenDB source could not be activated."
                };
            }
        }
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.RavenDBOASIS;
    public CosmicQueryCapabilities QueryCapabilities => RavenDbCqlCompiler.Capabilities;

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit RavenDB target required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "Result budget must be between 1 and 10,000.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            // The authorized catalogue comes from scope and read access; content compiles to one RQL query.
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var catalogue = RavenDbCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            var content = RavenDbCqlCompiler.CompileNative(plan.Query, QueryProviderType);
            if (content.IsError) return Error(content.ErrorCode, content.Message);
            var selected = RavenDbCqlCompiler.Compile(plan.Query, QueryProviderType);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured RavenDB database before querying.");
            if (selected.IsError)
                return await ExecuteContentQueryAsync(plan, catalogue.Result, content.Result, maximumResults, cancellationToken);

            var rows = new List<IHolon>();
            long decodedBytes = 0;
            if (selected.Result.Count != 0)
            {
                // A single bounded native multi-load, with no index/table scan or local predicate.
                var keys = selected.Result.Select(id => $"OasisHolons/{id:D}").ToArray();
                using var session = GetStore().OpenAsyncSession(new SessionOptions { NoTracking = true, NoCaching = true });
                var records = await session.LoadAsync<HolonDoc>(keys, cancellationToken);
                if (records.Keys.Any(key => !keys.Contains(key, StringComparer.Ordinal)))
                    throw new InvalidDataException("RavenDB returned an identity outside the selected native keys.");
                for (var index = 0; index < keys.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!records.TryGetValue(keys[index], out var record) || record == null) continue;
                    if (record.Id != keys[index] || record.DataJson == null)
                        throw new InvalidDataException("Native document differs from the selected identity.");
                    decodedBytes = checked(decodedBytes + Encoding.UTF8.GetByteCount(record.DataJson));
                    if (decodedBytes > 4 * 1024 * 1024)
                        return Error("CQL_QUERY_LIMIT", "Complete decoded payload exceeds 4 MiB.");
                    var row = Des<Holon>(record.DataJson);
                    if (row == null || row.Id != selected.Result[index] || !plan.Query.ReadAccess.CanRead(row))
                        throw new InvalidDataException("Native holon differs from read authority.");
                    if (record.IsDeleted || row.IsDeleted) continue;
                    row.Children = Array.Empty<IHolon>();
                    rows.Add(row);
                }
            }
            var page = rows.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults)
                return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException cause) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "RavenDB query cancelled; no partial rows published.", cause); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native RavenDB query failed; no partial rows published.", cause); }
    }

    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan, IReadOnlyList<Guid> catalogue,
        RavenDbCqlCompiler.NativeSelection content, int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (catalogue.Count == 0 || plan.Query.Limit == 0) return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true };
        var keys = catalogue.Select(id => $"OasisHolons/{id:D}").ToArray();
        using var session = GetStore().OpenAsyncSession(new SessionOptions { NoTracking = true, NoCaching = true });
        // Auto-indexes are eventually consistent: both queries wait for non-stale results so recent saves are not missed.
        var pending = await session.Advanced.AsyncRawQuery<HolonDoc>(
                "from HolonDocs where id() in ($cqlKeys) and (true and not (CqlContentVersion = $cqlVersion))")
            .AddParameter("cqlKeys", keys).AddParameter("cqlVersion", RavenDbCqlCompiler.ContentVersion)
            .WaitForNonStaleResults(TimeSpan.FromSeconds(15)).Take(1).ToListAsync(cancellationToken);
        if (pending.Count != 0)
            return Error("CQL_CONTENT_INDEX_INCOMPLETE", "Some authorized holons predate the RavenDB CQL content fields; re-save them before content queries.");
        var query = session.Advanced.AsyncRawQuery<HolonDoc>(
                "from HolonDocs where id() in ($cqlKeys) and IsDeleted = false and (" + content.Where + ") order by id()")
            .AddParameter("cqlKeys", keys);
        foreach (var (name, value) in content.Parameters) query = query.AddParameter(name, value);
        var records = await query.WaitForNonStaleResults(TimeSpan.FromSeconds(15))
            .Skip(plan.Query.Offset).Take(plan.Query.Limit ?? catalogue.Count).ToListAsync(cancellationToken);
        var admitted = new HashSet<string>(keys, StringComparer.Ordinal);
        var rows = new List<IHolon>();
        long decodedBytes = 0;
        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (record.Id == null || !admitted.Contains(record.Id) || record.DataJson == null)
                throw new InvalidDataException("RavenDB returned a document outside the authorized catalogue.");
            decodedBytes = checked(decodedBytes + Encoding.UTF8.GetByteCount(record.DataJson));
            if (decodedBytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "Complete decoded payload exceeds 4 MiB.");
            var row = Des<Holon>(record.DataJson);
            if (row == null || "OasisHolons/" + row.Id.ToString("D") != record.Id || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native holon differs from read authority.");
            row.Children = Array.Empty<IHolon>();
            rows.Add(row);
            if (rows.Count > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
        }
        var page = rows.ToArray();
        return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
    }
}
