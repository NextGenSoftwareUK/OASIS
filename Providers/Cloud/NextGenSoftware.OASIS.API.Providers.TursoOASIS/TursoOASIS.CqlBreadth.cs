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
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS;

/// <summary>Native CQL breadth over <c>oasis_holons.data_json</c> in Turso (libSQL): one parameterized SELECT
/// applies selection, ordering and paging through the shared SQLite-dialect compiler; rows are decoded only afterwards.</summary>
public partial class TursoOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public virtual ProviderType QueryProviderType => Core.Enums.ProviderType.TursoOASIS;
    public virtual CosmicQueryCapabilities QueryCapabilities => SqliteDialectCqlCompiler.Capabilities;

    public virtual async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit Turso target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var statement = SqliteDialectCqlCompiler.Compile(plan.Query, QueryProviderType, name => JsonNamingPolicy.CamelCase.ConvertName(name));
            if (statement.IsError) return Error(statement.ErrorCode, statement.Message);
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured Turso provider before querying.");
            var args = statement.Result.Arguments.Select(a => new LibSqlArg { Type = a.Type, Value = a.Value }).ToList();
            var reply = await ExecuteSqlAsync(statement.Result.Sql, args, cancellationToken).ConfigureAwait(false);
            if (reply.Cols is not { Count: 3 } || reply.Cols[0].Name != "id" || reply.Cols[1].Name != "data_json" || reply.Cols[2].Name != "is_deleted" || reply.Rows == null)
                throw new InvalidDataException("Turso did not return the exact native query projection.");
            var rows = new List<IHolon>();
            var payloadBytes = 0;
            foreach (var cells in reply.Rows)
            {
                if (cells.Count != 3 || cells[0].Type != "text" || cells[1].Type != "text" || cells[1].Value == null || !Guid.TryParseExact(cells[0].Value, "D", out var id))
                    throw new InvalidDataException("A Turso row did not match the native projection.");
                payloadBytes = checked(payloadBytes + Encoding.UTF8.GetByteCount(cells[1].Value!));
                if (payloadBytes > 4 * 1024 * 1024)
                    return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                var row = Des<Holon>(cells[1].Value);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row) || row.IsDeleted)
                    throw new InvalidDataException("Native Turso columns differ from the authorized canonical record.");
                row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey ??= new();
                row.ProviderUniqueStorageKey[QueryProviderType] = id.ToString("D");
                rows.Add(row);
                if (rows.Count > maximumResults)
                    return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly(rows.ToArray())) { IsLoaded = true, LoadedCount = rows.Count };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "Turso query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native Turso query failed; no partial result published.", cause); }
    }
}
