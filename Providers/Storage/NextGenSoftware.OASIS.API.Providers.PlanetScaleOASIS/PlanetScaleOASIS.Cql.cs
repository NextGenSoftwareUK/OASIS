using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PlanetScaleOASIS;

/// <summary>CQL for PlanetScale/MySQL: one parameterized native SELECT applies the authorized catalogue, live rows,
/// predicates, ordering and the window. No managed filtering or source scan.</summary>
public partial class PlanetScaleOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public ProviderType QueryProviderType => Core.Enums.ProviderType.PlanetScaleOASIS;
    public CosmicQueryCapabilities QueryCapabilities => MySqlFamilyCqlCompiler.CapabilitiesFor(QueryProviderType);

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit PlanetScale target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var catalogue = MySqlFamilyCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            var native = MySqlFamilyCqlCompiler.CompileNative(plan.Query, QueryProviderType);
            if (native.IsError) return Error(native.ErrorCode, native.Message);
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured PlanetScale provider before querying.");
            if (catalogue.Result.Count == 0 || plan.Query.Limit == 0)
                return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true, LoadedCount = 0 };

            await using var connection = new MySqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            var names = new List<string>();
            for (var i = 0; i < catalogue.Result.Count; i++)
            {
                command.Parameters.AddWithValue("@id" + i, catalogue.Result[i].ToString("D"));
                names.Add("@id" + i);
            }
            foreach (var (name, value) in native.Result.Parameters) command.Parameters.AddWithValue(name, value);
            command.Parameters.AddWithValue("@take", plan.Query.Limit ?? catalogue.Result.Count);
            command.Parameters.AddWithValue("@skip", plan.Query.Offset);
            command.CommandText = "SELECT id, is_deleted, data_json FROM oasis_holons WHERE id IN (" + string.Join(",", names) +
                ") AND is_deleted=0 AND (" + native.Result.Where + ") ORDER BY " + native.Result.OrderBy + " LIMIT @take OFFSET @skip";
            var admittedIds = new HashSet<Guid>(catalogue.Result);
            var rows = new List<IHolon>();
            long bytes = 0;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var id = Guid.ParseExact(reader.GetString(0), "D");
                var json = reader.GetString(2);
                bytes = checked(bytes + Encoding.UTF8.GetByteCount(json));
                if (bytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                var row = Des<Holon>(json);
                if (!admittedIds.Contains(id) || row == null || row.Id != id || reader.GetBoolean(1) || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("Native PlanetScale row differs from the authorized canonical record.");
                row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey[QueryProviderType] = id.ToString("D");
                rows.Add(row);
                if (rows.Count > maximumResults) return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            }
            var page = rows.ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "PlanetScale query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native PlanetScale query failed; no partial result published.", cause); }
    }
}
