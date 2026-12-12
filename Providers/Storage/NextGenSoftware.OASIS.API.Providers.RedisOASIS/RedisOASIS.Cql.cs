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

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS;

public partial class RedisOASIS : ICosmicQueryStorageProvider
{

    public static RedisOASIS ForOwnedRedisSandboxQueries(string password, Guid probeId)
        => new OwnedSandboxReadSource(password, probeId);

    private sealed class OwnedSandboxReadSource(string password, Guid probeId) :
        RedisOASIS($"redis:6379,user=oasisreader,password={password},connectTimeout=3500,asyncTimeout=3500",
            () => PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("CQL_REDIS_LOCAL_STORAGE_KEY")),
        ICosmicReadOnlyQueryActivation
    {
        public Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
            => ActivateOwnedSandboxQueryAsync(probeId, cancellationToken);
    }

    public ProviderType QueryProviderType => ProviderType.Value;
    private static readonly CosmicQueryCapabilities UnsupportedAliasCapabilities = new(CosmicQueryFeatures.None,
        Array.Empty<CosmicQueryFieldCapability>());
    // A protocol-compatible facade must explicitly bind its own authority.
    // Changing the mutable provider identity alone never grants query capabilities.
    protected virtual ProviderType CqlAuthority => Core.Enums.ProviderType.RedisOASIS;
    protected virtual OASISResult<IReadOnlyList<Guid>> CompileCqlSelection<T>(CosmicQuery<T> query)
        where T : IHolon => RedisCqlCompiler.Compile(query, QueryProviderType);

    public CosmicQueryCapabilities QueryCapabilities => QueryProviderType == CqlAuthority
        ? (_search != null ? RediSearchCqlCompiler.Capabilities(_search.Value) : RedisCqlCompiler.Capabilities) : UnsupportedAliasCapabilities;

    protected async Task<OASISResult<bool>> ActivateOwnedSandboxQueryAsync(Guid probeId, CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            var stored = await Backend.GetAsync(RecordKey("holon", probeId), deadline.Token);
            var row = stored == null ? null : OasisJson.DeserializeStored<Holon>(stored);
            if (row == null || row.Id != probeId || !row.IsPublic || row.IsDeleted)
                throw new InvalidDataException("The native teaching record did not match its exact public identity.");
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
                Message = "The owned native query source could not be activated."
            };
        }
    }

    protected async Task<OASISResult<bool>> ActivateOwnedSandboxQueryAsync(Guid probeId, CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            var stored = await Backend.GetAsync(RecordKey("holon", probeId), deadline.Token);
            var row = stored == null ? null : OasisJson.DeserializeStored<Holon>(stored);
            if (row == null || row.Id != probeId || !row.IsPublic || row.IsDeleted)
                throw new InvalidDataException("The native teaching record did not match its exact public identity.");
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
                Message = "The owned native query source could not be activated."
            };
        }
    }

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit Redis target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var selection = _search != null ? await SearchIdsAsync(plan.Query, cancellationToken).ConfigureAwait(false) : CompileCqlSelection(plan.Query);
            if (selection.IsError) return Error(selection.ErrorCode, selection.Message);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured Redis provider before querying.");

            var rows = new List<IHolon>();
            var payloadBytes = 0;
            foreach (var id in selection.Result)
            {
                // Reuse the shipping encrypted backend and canonical save key.
                // It resolves opaque Redis keys and authenticates/decrypts each record.
                // Never scan the keyspace or substitute a plaintext source.
                cancellationToken.ThrowIfCancellationRequested();
                var json = await Backend.GetAsync(RecordKey("holon", id), cancellationToken).ConfigureAwait(false);
                if (json == null) continue;
                payloadBytes = checked(payloadBytes + Encoding.UTF8.GetByteCount(json));
                if (payloadBytes > 4 * 1024 * 1024)
                    return Error("CQL_QUERY_LIMIT", "The complete canonical response exceeds 4 MiB.");
                var row = OasisJson.DeserializeStored<Holon>(json);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("Native Redis record differs from the authorized identity.");
                if (row.IsDeleted || (_search != null && !row.IsPublic)) continue; // a stale mirror entry never leaks
                row.Children = Array.Empty<IHolon>();
                rows.Add(row);
            }

            // Key reads may observe different moments. No database-wide or
            // cross-provider snapshot is claimed by this bounded profile.
            IEnumerable<IHolon> ordered = rows;
            if (_search != null && plan.Query.Orderings.Count > 0)
            {
                // Ordinal text, NULL smallest, id breaks ties: the same order every COSMIC provider returns.
                IOrderedEnumerable<IHolon>? sorted = null;
                foreach (var ordering in plan.Query.Orderings)
                {
                    Func<IHolon, string> key = ordering.Path.Segments.Single() == "Id" ? h => h.Id.ToString("D") : h => h.Name ?? "";
                    sorted = sorted == null
                        ? (ordering.Descending ? rows.OrderByDescending(key, StringComparer.Ordinal) : rows.OrderBy(key, StringComparer.Ordinal))
                        : (ordering.Descending ? sorted.ThenByDescending(key, StringComparer.Ordinal) : sorted.ThenBy(key, StringComparer.Ordinal));
                }
                ordered = sorted!.ThenBy(h => h.Id.ToString("D"), StringComparer.Ordinal);
            }
            var page = ordered.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults)
                return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "Redis query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native Redis native-key query failed; no partial result published.", cause); }
    }
}
