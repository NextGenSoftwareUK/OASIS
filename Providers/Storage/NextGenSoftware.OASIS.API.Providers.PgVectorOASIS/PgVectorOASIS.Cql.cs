using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PgVectorOASIS;

/// <summary>Native CQL over the pgvector <c>doc JSONB</c> column through the shared PostgreSQL compiler.
/// One parameterized SELECT applies selection, ordering and paging; rows are only materialized afterwards.</summary>
public partial class PgVectorOASIS : ICosmicQueryStorageProvider
{
    public static PgVectorOASIS ForOwnedSandboxQueries(string password)
        => new OwnedSandboxReadSource(password);

    private sealed class OwnedSandboxReadSource(string password) : PgVectorOASIS(new NpgsqlConnectionStringBuilder
    {
        Host = "pgvector", Port = 5432, Database = "oasis_pgvector", Username = "oasis_reader", Password = password,
        SslMode = SslMode.Disable, Pooling = false, Timeout = 5, CommandTimeout = 5
    }.ConnectionString), ICosmicReadOnlyQueryActivation
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                await using var connection = new NpgsqlConnection(((PgVectorOASIS)this)._connectionString);
                await connection.OpenAsync(cancellationToken);
                await using var query = new NpgsqlCommand(
                    "SELECT to_regtype('vector') IS NOT NULL AND has_table_privilege(current_user, 'public.oasis_holons', 'SELECT')",
                    connection);
                if (await query.ExecuteScalarAsync(cancellationToken) is not true)
                    throw new InvalidOperationException("Owned pgvector schema or reader grant is unavailable.");
                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false) { IsError = true, ErrorCount = 1, Exception = error,
                    ErrorCode = error is OperationCanceledException ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned pgvector query source could not be activated." };
            }
        }
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.PgVectorOASIS;
    public CosmicQueryCapabilities QueryCapabilities => PostgreSqlCqlCompiler.CapabilitiesFor(Core.Enums.ProviderType.PgVectorOASIS);

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit pgvector target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var selection = PostgreSqlCqlCompiler.CompileNative(plan.Query, QueryProviderType, Core.Enums.ProviderType.PgVectorOASIS, PostgreSqlCqlTable.PgVector);
            if (selection.IsError) return Error(selection.ErrorCode, selection.Message);
            await using var command = selection.Result;
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured pgvector provider before querying.");
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            command.Connection = connection;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var rows = new List<IHolon>();
            var payloadBytes = 0;
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var id = reader.GetGuid(0);
                var json = reader.GetString(1);
                payloadBytes = checked(payloadBytes + Encoding.UTF8.GetByteCount(json));
                if (payloadBytes > 4 * 1024 * 1024)
                    return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                var row = StoredRecordJson.DeserializeStored<Holon>(json);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row) || row.IsDeleted != reader.GetBoolean(2))
                    throw new InvalidDataException("Native pgvector columns differ from the authorized canonical record.");
                row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey[QueryProviderType] = id.ToString("D");
                rows.Add(row);
                if (rows.Count > maximumResults)
                    return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            }
            var page = rows.ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "pgvector query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native pgvector query failed; no partial result published.", cause); }
    }
}
