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
using Npgsql;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

public partial class PostgreSQLOASIS : ICosmicQueryStorageProvider
{
    public static PostgreSQLOASIS ForOwnedSandboxQueries(string password)
        => new OwnedSandboxReadSource(password);

    private sealed class OwnedSandboxReadSource(string password) : PostgreSQLOASIS(new NpgsqlConnectionStringBuilder
    {
        Host = "postgres", Port = 5432, Database = "oasis_postgres", Username = "oasis_reader", Password = password,
        SslMode = SslMode.Disable, Pooling = false, Timeout = 5, CommandTimeout = 5
    }.ConnectionString), ICosmicReadOnlyQueryActivation
    {
        public Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
            => ActivateOwnedPostgresQueryAsync(cancellationToken);
    }

    protected async Task<OASISResult<bool>> ActivateOwnedPostgresQueryAsync(CancellationToken cancellationToken, bool requireTimescaleHypertable = false)
    {
        IsProviderActivated = false;
        try
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using var query = new NpgsqlCommand(
                "SELECT has_table_privilege(current_user, 'public.oasis_holons', 'SELECT') " +
                "AND NOT has_table_privilege(current_user, 'public.oasis_holons', 'INSERT,UPDATE,DELETE,TRUNCATE')",
                connection);
            if (requireTimescaleHypertable)
                query.CommandText += " AND EXISTS (SELECT 1 FROM timescaledb_information.hypertables " +
                    "WHERE hypertable_schema = 'public' AND hypertable_name = 'oasis_holons')";
            if (await query.ExecuteScalarAsync(cancellationToken) is not true)
                throw new InvalidOperationException("The owned PostgreSQL reader lacks an exact read-only table grant.");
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
                Message = "The owned PostgreSQL source could not be activated."
            };
        }
    }

    public ProviderType QueryProviderType => ProviderType.Value;
    private static readonly CosmicQueryCapabilities UnsupportedAliasCapabilities = new(CosmicQueryFeatures.None,
        Array.Empty<CosmicQueryFieldCapability>());
    // A product opts in explicitly; changing a provider enum cannot inherit certification.
    protected virtual ProviderType NativeBoundedQueryAuthority => Core.Enums.ProviderType.PostgreSQLOASIS;
    public CosmicQueryCapabilities QueryCapabilities => QueryProviderType == NativeBoundedQueryAuthority
        ? PostgreSqlCqlCompiler.CapabilitiesFor(NativeBoundedQueryAuthority) : UnsupportedAliasCapabilities;

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit PostgreSQL target is required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var selection = PostgreSqlCqlCompiler.CompileNative(plan.Query, QueryProviderType, NativeBoundedQueryAuthority);
            if (selection.IsError) return Error(selection.ErrorCode, selection.Message);
            await using var command = selection.Result;
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured PostgreSQL provider before querying.");

            // One parameterized native SELECT applies selection/paging before
            // canonical JSON materialization. No managed predicate/source scan.
            // The provider's own connection profile (e.g. Nile's builtin-type, unpooled sessions) applies to CQL too.
            await using var connection = CreateConnection();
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
                var row = await ReadKeyedStoredRecordAsync<Holon>(id, json, 0).ConfigureAwait(false);
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row) || row.IsDeleted != reader.GetBoolean(2))
                    throw new InvalidDataException("Native PostgreSQL columns differ from the authorized canonical record.");
                row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey[QueryProviderType] = id.ToString("D");
                rows.Add(row);
                if (rows.Count > maximumResults)
                    return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            }
            // PostgreSQL provides one statement snapshot; federation still reads
            // different providers at different observation times.
            var page = rows.ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "PostgreSQL query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native PostgreSQL native-key query failed; no partial result published.", cause); }
    }
}
