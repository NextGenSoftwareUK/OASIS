using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS;

/// <summary>Native CQL: one parameterized ArcadeDB SQL SELECT over the authorized catalogue applies selection,
/// ordering and paging before any record is materialized.</summary>
public partial class ArcadeDBOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public static ArcadeDBOASIS ForOwnedSandboxQueries(string password)
        => new OwnedSandboxReadSource(password);

    private sealed class OwnedSandboxReadSource(string password) :
        ArcadeDBOASIS("http://arcadedb:2480", "oasis_reader", password), ICosmicReadOnlyQueryActivation, IDisposable
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                await ((ArcadeDBOASIS)this).QueryRowsAsync("SELECT oasisId FROM Holon LIMIT 1", new(), cancellationToken);
                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false) { IsError = true, ErrorCount = 1, Exception = error,
                    ErrorCode = error is OperationCanceledException ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned ArcadeDB query source could not be activated." };
            }
        }

        public void Dispose() => ((ArcadeDBOASIS)this)._http.Dispose();
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.ArcadeDBOASIS;
    public CosmicQueryCapabilities QueryCapabilities => ArcadeDbCqlCompiler.Capabilities;

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit ArcadeDB target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var catalogue = ArcadeDbCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            var content = ArcadeDbCqlCompiler.CompileNative(plan.Query, QueryProviderType);
            if (content.IsError) return Error(content.ErrorCode, content.Message);
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured ArcadeDB provider before querying.");
            if (catalogue.Result.Count == 0 || plan.Query.Limit == 0)
                return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true };

            var keys = catalogue.Result.Select(id => id.ToString("D")).ToArray();
            // Records written before the content fields would be silently missed, so they refuse the query.
            var pending = await QueryRowsAsync($"SELECT count(*) AS pending FROM {CollHolons} WHERE oasisId IN :cqlKeys AND (cqlVersion IS NULL OR cqlVersion <> :cqlVersion)",
                new() { ["cqlKeys"] = keys, ["cqlVersion"] = ArcadeDbCqlCompiler.ContentVersion }, cancellationToken);
            if (pending.Count != 1 || pending[0].GetProperty("pending").GetInt64() != 0)
                return Error("CQL_CONTENT_INDEX_INCOMPLETE", "Some authorized holons predate the ArcadeDB CQL content fields; re-save them before content queries.");

            var parameters = new Dictionary<string, object>(content.Result.Parameters)
            {
                ["cqlKeys"] = keys, ["cqlTake"] = plan.Query.Limit ?? keys.Length, ["cqlSkip"] = plan.Query.Offset
            };
            var records = await QueryRowsAsync($"SELECT oasisId, doc FROM {CollHolons} WHERE oasisId IN :cqlKeys AND cqlDeleted = false AND (" +
                content.Result.Where + ") ORDER BY " + content.Result.OrderBy + " SKIP :cqlSkip LIMIT :cqlTake", parameters, cancellationToken);
            var admitted = new HashSet<Guid>(catalogue.Result);
            var rows = new List<IHolon>();
            long decodedBytes = 0;
            foreach (var record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var json = record.GetProperty("doc").GetString();
                if (json == null || !Guid.TryParseExact(record.GetProperty("oasisId").GetString(), "D", out var id) || !admitted.Contains(id))
                    throw new InvalidDataException("Native ArcadeDB record is outside the authorized catalogue.");
                decodedBytes = checked(decodedBytes + Encoding.UTF8.GetByteCount(json));
                if (decodedBytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                var row = StoredRecordJson.DeserializeStored<Holon>(json);
                if (row == null || row.Id != id || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("Native ArcadeDB record differs from the authorized canonical record.");
                row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey[QueryProviderType] = id.ToString("D");
                rows.Add(row);
                if (rows.Count > maximumResults) return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            }
            var page = rows.ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException cause) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "ArcadeDB query cancelled; no partial result published.", cause); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native ArcadeDB query failed; no partial result published.", cause); }
    }

    private async Task<List<JsonElement>> QueryRowsAsync(string sql, Dictionary<string, object> parameters, CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsync($"{_baseUrl}/api/v1/query/{Database}",
            Json(new { language = "sql", command = sql, @params = parameters }), cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response).ConfigureAwait(false);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        if (!document.RootElement.TryGetProperty("result", out var rows) || rows.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("ArcadeDB query response has no result array.");
        return rows.EnumerateArray().Select(row => row.Clone()).ToList();
    }
}
