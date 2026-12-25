using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using Couchbase.Query;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS;

public partial class CouchbaseOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public static CouchbaseOASIS ForOwnedSandboxQueries(string password, Guid probeId)
        => new OwnedSandboxReadSource(password, probeId);

    private sealed class OwnedSandboxReadSource(string password, Guid probeId) :
        CouchbaseOASIS("couchbase://couchbase", "oasis_reader", password, "oasis"), ICosmicReadOnlyQueryActivation, IDisposable
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await GetBucketAsync();
                var count = 0;
                await foreach (var stored in ReadNativeCqlAsync(new[] { probeId }, cancellationToken))
                {
                    var record = Des<Holon>(stored.DataJson);
                    if (++count != 1 || stored.Key != probeId.ToString("D") || stored.Id != stored.Key ||
                        stored.IsDeleted || record == null || record.Id != probeId || !record.IsPublic || record.IsDeleted)
                        throw new InvalidDataException("The native Couchbase teaching record did not match its public identity.");
                }
                if (count != 1)
                    throw new InvalidDataException("The native Couchbase teaching record is missing.");
                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                Exception activationFailure = error;
                try { await DeActivateProviderAsync(); }
                catch (Exception cleanupError) { activationFailure = new AggregateException(error, cleanupError); }
                return new(false)
                {
                    IsError = true,
                    ErrorCount = 1,
                    Exception = activationFailure,
                    ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned Couchbase query source could not be activated."
                };
            }
        }

        public void Dispose() => DeActivateProviderAsync().GetAwaiter().GetResult();
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.CouchbaseOASIS;
    public CosmicQueryCapabilities QueryCapabilities => CouchbaseCqlCompiler.Capabilities;

    protected sealed class NativeCqlDocument
    {
        public NativeCqlDocument() { }
        public string Key { get; set; } = "";
        public string Id { get; set; } = "";
        public bool IsDeleted { get; set; }
        public string DataJson { get; set; } = "";
    }

    protected virtual async IAsyncEnumerable<NativeCqlDocument> ReadNativeCqlAsync(
        IReadOnlyList<Guid> ids, [EnumeratorCancellation] CancellationToken cancellation)
    {
        var options = new QueryOptions().Readonly(true).Timeout(TimeSpan.FromSeconds(15))
            .CancellationToken(cancellation).Parameter("keys", ids.Select(id => id.ToString("D")).ToArray());
        // USE KEYS is a native key-constrained SQL++ read, independent of a primary-index scan.
        using var response = await _cluster!.QueryAsync<NativeCqlDocument>(
            $"SELECT META(h).id AS `Key`, h.id AS `Id`, h.isDeleted AS `IsDeleted`, h.dataJson AS `DataJson` " +
            $"FROM `{_bucketName}`.`_default`.`holons` AS h USE KEYS $keys", options);
        await foreach (var record in response.Rows.WithCancellation(cancellation))
            yield return record;
        if (response.MetaData.Status != QueryStatus.Success)
            throw new InvalidDataException("Native query did not complete successfully.");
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
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit Couchbase target required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "Result budget must be between 1 and 10,000.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            // The authorized catalogue comes from scope and read access; content compiles to one SQL++ query.
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var catalogue = CouchbaseCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            var content = CouchbaseCqlCompiler.CompileNative(plan.Query, QueryProviderType);
            if (content.IsError) return Error(content.ErrorCode, content.Message);
            var selected = CouchbaseCqlCompiler.Compile(plan.Query, QueryProviderType);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate configured Couchbase collections before querying.");
            if (selected.IsError)
                return await ExecuteContentQueryAsync(plan, catalogue.Result, content.Result, maximumResults, cancellationToken);
            var rows = new Dictionary<Guid, IHolon>();
            var seen = new HashSet<Guid>();
            long bytes = 0;
            if (selected.Result.Count != 0)
            {
                await foreach (var record in ReadNativeCqlAsync(selected.Result, cancellationToken).WithCancellation(cancellationToken))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!Guid.TryParseExact(record.Key, "D", out var id) || record.Key != id.ToString("D") ||
                        record.Id != record.Key || !selected.Result.Contains(id) || !seen.Add(id))
                        throw new InvalidDataException("Native key/identity differs from admitted catalogue.");
                    bytes = checked(bytes + Encoding.UTF8.GetByteCount(record.DataJson));
                    if (bytes > 4 * 1024 * 1024)
                        return Error("CQL_QUERY_LIMIT", "Complete decoded payload exceeds 4 MiB.");
                    var row = Des<Holon>(record.DataJson);
                    if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                        throw new InvalidDataException("Native holon differs from read authority.");
                    if (record.IsDeleted || row.IsDeleted) continue;
                    row.Children = Array.Empty<IHolon>();
                    rows.Add(id, row);
                }
            }
            var page = selected.Result.Where(rows.ContainsKey).Select(id => rows[id])
                .Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults)
                return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException cause) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "Couchbase query cancelled; no partial rows published.", cause); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native Couchbase query failed; no partial rows published.", cause); }
    }

    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan, IReadOnlyList<Guid> catalogue,
        CouchbaseCqlCompiler.NativeSelection content, int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (catalogue.Count == 0 || plan.Query.Limit == 0) return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true };
        var options = new QueryOptions().Readonly(true).Timeout(TimeSpan.FromSeconds(15)).CancellationToken(cancellationToken)
            .Parameter("cqlKeys", catalogue.Select(id => id.ToString("D")).ToArray())
            .Parameter("cqlTake", plan.Query.Limit ?? catalogue.Count).Parameter("cqlSkip", plan.Query.Offset);
        foreach (var (name, value) in content.Parameters) options.Parameter(name, value);
        // USE KEYS constrains the read to the authorized keys; filter, order and window run in SQL++.
        using var response = await _cluster!.QueryAsync<NativeCqlDocument>(
            "SELECT META(h).id AS `Key`, h.id AS `Id`, h.isDeleted AS `IsDeleted`, h.dataJson AS `DataJson` " +
            $"FROM `{_bucketName}`.`_default`.`holons` AS h USE KEYS $cqlKeys LET d = DECODE_JSON(h.dataJson) " +
            "WHERE IFMISSINGORNULL(h.isDeleted, FALSE) = FALSE AND (" + content.Where + ") ORDER BY " + content.OrderBy +
            " LIMIT $cqlTake OFFSET $cqlSkip", options);
        var admitted = new HashSet<Guid>(catalogue);
        var rows = new List<IHolon>();
        long bytes = 0;
        await foreach (var record in response.Rows.WithCancellation(cancellationToken))
        {
            if (!Guid.TryParseExact(record.Key, "D", out var id) || record.Key != id.ToString("D") || record.Id != record.Key || !admitted.Contains(id))
                throw new InvalidDataException("Native key/identity differs from admitted catalogue.");
            bytes = checked(bytes + Encoding.UTF8.GetByteCount(record.DataJson));
            if (bytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "Complete decoded payload exceeds 4 MiB.");
            var row = Des<Holon>(record.DataJson);
            if (row == null || row.Id != id || record.IsDeleted || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native holon differs from read authority.");
            row.Children = Array.Empty<IHolon>();
            rows.Add(row);
            if (rows.Count > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
        }
        if (response.MetaData.Status != QueryStatus.Success)
            throw new InvalidDataException("Native query did not complete successfully.");
        var page = rows.ToArray();
        return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
    }
}
