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

namespace NextGenSoftware.OASIS.API.Providers.DuckDBOASIS;

public partial class DuckDBOASIS : ICosmicQueryStorageProvider
{
    public ProviderType QueryProviderType => ProviderType.Value;
    private static readonly CosmicQueryCapabilities UnsupportedAliasCapabilities = new(CosmicQueryFeatures.None,
        Array.Empty<CosmicQueryFieldCapability>());
    public CosmicQueryCapabilities QueryCapabilities => QueryProviderType == Core.Enums.ProviderType.DuckDBOASIS
        ? DuckDbCqlCompiler.Capabilities : UnsupportedAliasCapabilities;

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit DuckDB target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            // The authorized catalogue comes from scope and read access; content compiles to native SQL.
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var selection = DuckDbCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (selection.IsError) return Error(selection.ErrorCode, selection.Message);
            var native = DuckDbCqlCompiler.CompileNative(plan.Query, QueryProviderType);
            if (native.IsError) return Error(native.ErrorCode, native.Message);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured DuckDB provider before querying.");

            if (plan.Query.Limit == 0 || selection.Result.Count == 0)
                return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true, LoadedCount = 0 };

            // Bind only authorized canonical UUID strings. Predicates and paging
            // execute in DuckDB; no managed filter or unbounded source scan.
            await using var connection = new DuckDB.NET.Data.DuckDBConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            var names = selection.Result.Select((id, index) => "id" + index).ToArray();
            command.CommandText = "SELECT id,doc FROM oasis_holons WHERE id IN (" +
                string.Join(",", names.Select(name => "$" + name)) + ") " +
                "AND CAST(json_extract(doc,'$.IsDeleted') AS BOOLEAN)=FALSE AND (" + native.Result.Where + ") ORDER BY " +
                native.Result.OrderBy + " LIMIT $take OFFSET $skip";
            for (var i = 0; i < names.Length; i++)
                AddParam(command, names[i], selection.Result[i].ToString("D"));
            foreach (var (name, value) in native.Result.Parameters)
            {
                var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value; command.Parameters.Add(parameter);
            }
            var take = command.CreateParameter(); take.ParameterName = "take"; take.Value = plan.Query.Limit ?? selection.Result.Count; command.Parameters.Add(take);
            var skip = command.CreateParameter(); skip.ParameterName = "skip"; skip.Value = plan.Query.Offset; command.Parameters.Add(skip);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var rows = new List<IHolon>();
            var payloadBytes = 0;
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var id = Guid.ParseExact(reader.GetString(0), "D");
                var json = reader.GetString(1);
                payloadBytes = checked(payloadBytes + Encoding.UTF8.GetByteCount(json));
                if (payloadBytes > 4 * 1024 * 1024)
                    return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                var row = DecodeStored<Holon>(json);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row) || row.IsDeleted)
                    throw new InvalidDataException("Native DuckDB columns differ from the authorized canonical record.");
                row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey[QueryProviderType] = id.ToString("D");
                rows.Add(row);
                if (rows.Count > maximumResults)
                    return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            }
            // The native provider owns statement isolation. Federation observes
            // providers separately; no distributed snapshot is claimed.
            var page = rows.ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "DuckDB query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native DuckDB native-key query failed; no partial result published.", cause); }
    }
}
