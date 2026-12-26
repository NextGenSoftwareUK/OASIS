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
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS
{
    /// <summary>Native CQL breadth over the D1 record table: one parameterized SELECT over
    /// <c>oasis_records_v2(record_key, record_value)</c> through the shared SQLite-dialect compiler (D1 is SQLite);
    /// rows are decoded and authorized only afterwards.</summary>
    public partial class CloudflareD1OASIS : ICosmicQueryStorageProvider
    {
        public global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType QueryProviderType => ProviderType.Value;
        public CosmicQueryCapabilities QueryCapabilities => SqliteDialectCqlCompiler.Capabilities;

        private SqliteCqlTable RecordTable => new("oasis_records_v2", "record_key", "record_value", id => RecordKey("holon", id), null);

        public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
        {
            OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception cause = null)
                => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
            try
            {
                if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                    return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit D1 target is required.");
                if (maximumResults < 1 || maximumResults > 10000)
                    return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
                var admitted = QueryCapabilities.AdmitPlan(plan);
                if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
                // D1 stores StoredRecordJson (declared property names); no name mapping.
                var statement = SqliteDialectCqlCompiler.Compile(plan.Query, QueryProviderType, name => name, RecordTable);
                if (statement.IsError) return Error(statement.ErrorCode, statement.Message);
                if (!IsProviderActivated)
                    return Error("CQL_PROVIDER_INACTIVE", "Activate the configured D1 provider before querying.");
                var rows = await ((D1KeyValueBackend)Backend).QueryAsync(statement.Result.Sql,
                    statement.Result.Arguments.Select(argument => argument.Value).ToArray(), cancellationToken).ConfigureAwait(false);
                var found = new List<IHolon>();
                var payloadBytes = 0;
                foreach (var cells in rows)
                {
                    var key = cells["id"].GetString() ?? throw new InvalidDataException("A D1 row has no record key.");
                    var json = cells["data_json"].GetString() ?? throw new InvalidDataException("A D1 row has no record value.");
                    payloadBytes = checked(payloadBytes + Encoding.UTF8.GetByteCount(json));
                    if (payloadBytes > 4 * 1024 * 1024)
                        return Error("CQL_QUERY_LIMIT", "The complete decoded response exceeds 4 MiB.");
                    var row = StoredRecordJson.DeserializeStored<Holon>(json);
                    if (row == null || row.Id == Guid.Empty || key != RecordKey("holon", row.Id) || !plan.Query.ReadAccess.CanRead(row) || row.IsDeleted)
                        throw new InvalidDataException("Native D1 columns differ from the authorized canonical record.");
                    row.Children = Array.Empty<IHolon>();
                    row.ProviderUniqueStorageKey ??= new();
                    row.ProviderUniqueStorageKey[QueryProviderType] = row.Id.ToString("D");
                    found.Add(row);
                    if (found.Count > maximumResults)
                        return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
                }
                cancellationToken.ThrowIfCancellationRequested();
                return new(Array.AsReadOnly(found.ToArray())) { IsLoaded = true, LoadedCount = found.Count };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            { return Error("CQL_QUERY_CANCELLED", "D1 query cancelled; no partial result published.", new OperationCanceledException(cancellationToken)); }
            catch (Exception cause)
            { return Error("CQL_QUERY_FAILED", "Native D1 query failed; no partial result published.", cause); }
        }
    }
}
