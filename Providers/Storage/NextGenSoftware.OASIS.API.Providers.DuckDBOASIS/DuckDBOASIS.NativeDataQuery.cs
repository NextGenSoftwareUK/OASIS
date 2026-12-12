using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DuckDBOASIS
{
    public partial class DuckDBOASIS : INativeDataSnapshotQueryProvider, INativeDataProjectionQueryProvider
    {
        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("DuckDB virtual mappings require a named uploaded file.")
                : DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            string matchField, object matchValue, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var filters = NativeRecordFilter.CaptureEqualities(matches);
                return QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);
            }
            catch (ArgumentException)
            {
                return Task.FromResult(RefuseQuery("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
            }
        }

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsCoreAsync(sourceName, filters, fields, limit, connection, cancellationToken, snapshotRead: false);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeSnapshotRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsCoreAsync(sourceName, filters, fields, limit, connection, cancellationToken, snapshotRead: true);

        public async Task<OASISResult<IReadOnlyList<NativeProjectionRow>>> QueryNativeProjectionRecordsAsync(
            string sourceName, IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<NativeProjectionColumn> columns,
            int limit, NativeConnection connection = null, CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<string, Type> domains;
            try
            {
                columns = NativeProjectionColumn.Capture(columns);
                if (columns.Any(column => column.Function != NativeRecordFunction.None))
                    throw new ArgumentException("The DuckDB reader admits direct projection columns.");
                domains = columns.Select(column => (column.Field, column.InputType)).Distinct()
                    .ToDictionary(column => column.Field, column => column.InputType, StringComparer.Ordinal);
            }
            catch (ArgumentException)
            {
                return new OASISResult<IReadOnlyList<NativeProjectionRow>> { IsError = true, ErrorCount = 1,
                    ErrorCode = "NATIVE_PROJECTION_QUERY_INVALID", Message = "Select direct columns with one declared domain per source field." };
            }

            var records = await QueryNativeRecordsCoreAsync(sourceName, filters, domains.Keys.ToArray(), limit, connection,
                cancellationToken, snapshotRead: false, projectedDomains: domains).ConfigureAwait(false);
            if (records.IsError)
                return new OASISResult<IReadOnlyList<NativeProjectionRow>> { IsError = true, ErrorCount = records.ErrorCount,
                    ErrorCode = records.ErrorCode, Message = records.Message };

            cancellationToken.ThrowIfCancellationRequested();
            var rows = records.Result.Select(record => new NativeProjectionRow(record.SourceName, record.NativeKey,
                columns.Select(column => record.Fields[column.Field] is { } value
                    ? new NativeProjectionCell(NativeProjectionValueState.Present, value)
                    : new NativeProjectionCell(NativeProjectionValueState.Null)).ToArray())).ToArray();
            return NativeProjectionResults.Capture(sourceName, columns, rows, limit, cancellationToken: cancellationToken);
        }

        private async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsCoreAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection, CancellationToken cancellationToken, bool snapshotRead,
            IReadOnlyDictionary<string, Type> projectedDomains = null)
        {
            var minimumFields = projectedDomains == null ? 1 : 0;
            string[] requested;
            try
            {
                filters = snapshotRead || projectedDomains != null
                    ? NativeRecordFilter.CaptureForProjection(filters)
                    : NativeRecordFilter.Capture(filters);
                if (string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > 128 || fields == null ||
                    fields.Count < minimumFields || fields.Count > 32 || limit < 1 || limit > (snapshotRead ? 200 : 100))
                    throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Length < minimumFields || requested.Length > 32 ||
                    requested.Any(field => string.IsNullOrWhiteSpace(field) || field.Length > 128 || field.Any(char.IsControl)) ||
                    requested.Distinct(StringComparer.Ordinal).Count() != requested.Length ||
                    filters.Any(filter => filter.Function != NativeRecordFunction.None ||
                        filter.Operator is not (CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual) ||
                        filter.Value is not (string { Length: <= 4096 } or bool or int or long)))
                    throw new ArgumentException();
            }
            catch (ArgumentException)
            {
                return RefuseQuery("NATIVE_QUERY_INVALID", "Select original scalar fields and bounded equality or inequality predicates.");
            }

            try
            {
                using var upload = await OpenNativeUploadAsync(connection, cancellationToken).ConfigureAwait(false);
                var available = await NativeTablesAsync(upload.Connection, cancellationToken).ConfigureAwait(false);
                if (!available.Contains(sourceName, StringComparer.Ordinal))
                    return RefuseQuery("NATIVE_QUERY_INVALID", "The uploaded DuckDB file does not admit that base table.");
                var keys = await NativePrimaryKeyAsync(upload.Connection, sourceName, cancellationToken).ConfigureAwait(false);
                var columns = await NativeColumnsAsync(upload.Connection, sourceName, cancellationToken).ConfigureAwait(false);
                if (keys.Count == 0 || columns.Count > 128)
                    return RefuseQuery("NATIVE_QUERY_INVALID", "DuckDB virtual sources require a primary key and at most 128 columns.");
                var types = columns.ToDictionary(column => column.Name, column => column.ValueType, StringComparer.Ordinal);
                var selected = keys.Concat(requested).Distinct(StringComparer.Ordinal).ToArray();
                if (selected.Any(name => !types.TryGetValue(name, out var type) || type == null))
                    return RefuseQuery("NATIVE_QUERY_INVALID", "Selected fields and primary keys require an exact declared scalar type.");

                if (projectedDomains != null && projectedDomains.Any(column => types[column.Key] != column.Value))
                    return RefuseQuery("NATIVE_PROJECTION_QUERY_INVALID", "A selected column differs from its declared native scalar domain.");

                using var command = upload.Connection.CreateCommand();
                var predicates = new List<string>(filters.Count);
                for (var index = 0; index < filters.Count; index++)
                {
                    var filter = filters[index];
                    if (!types.TryGetValue(filter.Field, out var type) || type != filter.Value.GetType())
                        return RefuseQuery("NATIVE_QUERY_INVALID", "A predicate differs from the column's declared scalar type.");
                    var name = "p" + index;
                    var column = QuoteNative(filter.Field);
                    var isText = filter.Value is string;
                    var equality = filter.Operator == CosmicQueryComparisonOperator.Equal;
                    var left = isText ? $"encode({column})" : column;
                    var right = isText ? $"encode(${name})" : "$" + name;
                    var comparison = $"{left} {(equality ? "=" : "<>")} {right}";
                    predicates.Add(isText && !equality ? $"({comparison} OR {column} IS NULL)" : comparison);
                    AddVirtualParameter(command, name, filter.Value);
                }

                var where = predicates.Count == 0 ? "" : " WHERE " + string.Join(" AND ", predicates);
                command.CommandText = $"SELECT {string.Join(", ", selected.Select(QuoteNative))} " +
                    $"FROM main.{QuoteNative(sourceName)}{where} " +
                    $"ORDER BY {string.Join(", ", keys.Select(QuoteNative))} LIMIT $take";
                AddVirtualParameter(command, "take", limit);
                var rows = new List<NativeRecord>(limit);
                var bytes = 1048576L;
                using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var values = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var index = 0; index < selected.Length; index++)
                    {
                        var value = ToNativeScalar(reader.IsDBNull(index) ? null : reader.GetValue(index));
                        bytes -= value is string text ? Encoding.UTF8.GetByteCount(text) : 16;
                        values.Add(selected[index], value);
                    }
                    var key = JsonSerializer.Serialize(keys.Select(name => values[name]));
                    if (projectedDomains != null && key.Length > 4096)
                        return RefuseQuery("NATIVE_PROJECTION_RESULT_INVALID", "The native key exceeds the projection identity limits.");
                    bytes -= Encoding.UTF8.GetByteCount(key);
                    if (bytes < 0 || rows.Count == limit)
                        return RefuseQuery("NATIVE_QUERY_PAYLOAD_LIMIT", "The projected DuckDB rows exceed the output budget.");
                    rows.Add(new NativeRecord(sourceName, key, requested.ToDictionary(name => name, name => values[name], StringComparer.Ordinal)));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>>(rows.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                var refusal = new OASISResult<IReadOnlyList<NativeRecord>>();
                Refused(refusal, cause);
                return refusal;
            }
            catch (Exception cause) when (cause is DbException or InvalidOperationException or ArgumentException or IOException)
            {
                return RefuseQuery("NATIVE_QUERY_FAILED", "The read-only DuckDB query failed.");
            }
        }

        private static void AddVirtualParameter(DbCommand command, string name, object value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        private static OASISResult<IReadOnlyList<NativeRecord>> RefuseQuery(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
