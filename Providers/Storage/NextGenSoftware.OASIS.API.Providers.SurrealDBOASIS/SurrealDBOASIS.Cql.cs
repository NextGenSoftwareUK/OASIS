using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SurrealDb.Net.Models;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS;

public partial class SurrealDBOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public static SurrealDBOASIS ForOwnedSandboxQueries(string password, Guid probeId)
        => new OwnedSandboxReadSource(password, probeId);

    private sealed class OwnedSandboxReadSource(string password, Guid probeId) :
        SurrealDBOASIS("ws://surrealdb:8000/rpc", "oasis_reader", password, "oasis", "sandbox", "Database"),
        ICosmicReadOnlyQueryActivation
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(12));
                await using var client = await GetClientAsync(deadline.Token);
                var key = RecordId.From("oasis_holons", probeId.ToString("D"));
                var stored = await client.Select<HolonRecord>(key, deadline.Token);
                var row = Des<Holon>(stored?.DataJson);
                if (stored?.Id?.ToString() != key.ToString() || stored.IsDeleted ||
                    row == null || row.Id != probeId || !row.IsPublic || row.IsDeleted)
                    throw new InvalidDataException("The native SurrealDB teaching record did not match its exact public identity.");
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
                    Message = "The owned SurrealDB query source could not be activated."
                };
            }
        }
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.SurrealDBOASIS;
    public CosmicQueryCapabilities QueryCapabilities => SurrealDbCqlCompiler.Capabilities;

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit SurrealDB target required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "Result budget must be between 1 and 10,000.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            // The authorized catalogue comes from scope and read access; content compiles to one SurrealQL query.
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var catalogue = SurrealDbCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            var content = SurrealDbCqlCompiler.CompileNative(plan.Query, QueryProviderType);
            if (content.IsError) return Error(content.ErrorCode, content.Message);
            var selected = SurrealDbCqlCompiler.Compile(plan.Query, QueryProviderType);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate configured SurrealDB before querying.");
            if (selected.IsError)
                return await ExecuteContentQueryAsync(plan, catalogue.Result, content.Result, maximumResults, cancellationToken);

            await using var client = await GetClientAsync(cancellationToken);
            var rows = new List<IHolon>();
            long decodedBytes = 0;
            foreach (var id in selected.Result)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // A typed native record key cannot become SurrealQL or a table scan.
                var key = RecordId.From("oasis_holons", id.ToString("D"));
                var record = await client.Select<HolonRecord>(key, cancellationToken);
                if (record == null) continue;
                if (record.Id is null || record.Id.ToString() != key.ToString() || record.DataJson == null)
                    throw new InvalidDataException("Native SurrealDB record differs from selected key.");
                decodedBytes = checked(decodedBytes + Encoding.UTF8.GetByteCount(record.DataJson));
                if (decodedBytes > 4 * 1024 * 1024)
                    return Error("CQL_QUERY_LIMIT", "Complete decoded payload exceeds 4 MiB.");
                var row = Des<Holon>(record.DataJson);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("Native holon differs from read authority.");
                if (record.IsDeleted || row.IsDeleted) continue;
                row.Children = Array.Empty<IHolon>();
                rows.Add(row);
            }

            // Independent record reads: no database or federated snapshot guarantee.
            var page = rows.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults)
                return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException cause) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "SurrealDB query cancelled; no partial rows published.", cause); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native SurrealDB query failed; no partial rows published.", cause); }
    }

    private sealed class ContentRecord : HolonRecord { public string? cql_key { get; set; } }

    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan, IReadOnlyList<Guid> catalogue,
        SurrealDbCqlCompiler.NativeSelection content, int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (catalogue.Count == 0 || plan.Query.Limit == 0) return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true };
        var variables = new Dictionary<string, object?>(content.Variables)
        {
            ["cqlKeys"] = catalogue.Select(id => id.ToString("D")).ToArray(), ["cqlVersion"] = SurrealDbCqlCompiler.ContentVersion,
            ["cqlTake"] = plan.Query.Limit ?? catalogue.Count, ["cqlSkip"] = plan.Query.Offset
        };
        await using var client = await GetClientAsync(cancellationToken);
        // Statement 0: records written before the content fields would be silently missed, so they refuse the query.
        var response = await client.RawQuery(
            "SELECT count() AS pending FROM oasis_holons WHERE meta::id(id) IN $cqlKeys AND cql_content_version != $cqlVersion GROUP ALL; " +
            "SELECT *, meta::id(id) AS cql_key FROM oasis_holons WHERE meta::id(id) IN $cqlKeys AND cql_deleted != true AND (" + content.Where +
            ") ORDER BY " + content.OrderBy + " LIMIT $cqlTake START $cqlSkip;", variables, cancellationToken);
        var pending = response.GetValue<List<Dictionary<string, long>>>(0);
        if (pending != null && pending.Count > 0 && pending[0].TryGetValue("pending", out var count) && count != 0)
            return Error("CQL_CONTENT_INDEX_INCOMPLETE", "Some authorized holons predate the SurrealDB CQL content fields; re-save them before content queries.");
        var records = response.GetValue<List<ContentRecord>>(1) ?? new List<ContentRecord>();
        var admitted = new HashSet<Guid>(catalogue);
        var rows = new List<IHolon>();
        long decodedBytes = 0;
        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (record.DataJson == null || !Guid.TryParseExact(record.cql_key, "D", out var id) || !admitted.Contains(id))
                throw new InvalidDataException("Native SurrealDB record is outside the authorized catalogue.");
            decodedBytes = checked(decodedBytes + Encoding.UTF8.GetByteCount(record.DataJson));
            if (decodedBytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "Complete decoded payload exceeds 4 MiB.");
            var row = Des<Holon>(record.DataJson);
            if (row == null || row.Id != id || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native holon differs from read authority.");
            row.Children = Array.Empty<IHolon>();
            rows.Add(row);
            if (rows.Count > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
        }
        var page = rows.ToArray();
        return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
    }
}
