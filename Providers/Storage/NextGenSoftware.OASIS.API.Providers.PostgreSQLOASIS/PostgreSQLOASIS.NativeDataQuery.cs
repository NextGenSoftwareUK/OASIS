using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS
{
    public partial class PostgreSQLOASIS : INativeDataSnapshotQueryProvider
    {
        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("PostgreSQL virtual mappings require a named source connection.")
                : DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            string matchField, object matchValue, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            try
            {
                return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                    fields, limit, connection, cancellationToken);
            }
            catch (ArgumentException)
            {
                return Task.FromResult(RefuseNativeQuery("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
            }
        }

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsCoreAsync(sourceName, filters, fields, limit, connection, cancellationToken, snapshotRead: false);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeSnapshotRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            QueryNativeRecordsCoreAsync(sourceName, filters, fields, limit, connection, cancellationToken, snapshotRead: true);

        private async Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsCoreAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection, CancellationToken cancellationToken, bool snapshotRead)
        {
            string[] requested;
            try
            {
                filters = snapshotRead ? NativeRecordFilter.CaptureForProjection(filters) : NativeRecordFilter.Capture(filters);
                if (string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > 128 || limit < 1 || limit > (snapshotRead ? 200 : 100) ||
                    fields == null || fields.Count is < 1 or > 32)
                    throw new ArgumentException();
                requested = fields.ToArray();
                if (requested.Length is < 1 or > 32 || requested.Any(field => string.IsNullOrWhiteSpace(field) || field.Length > 128) ||
                    requested.Distinct(StringComparer.Ordinal).Count() != requested.Length ||
                    filters.Any(filter => filter.Function != NativeRecordFunction.None ||
                        filter.Operator is not (CosmicQueryComparisonOperator.Equal or CosmicQueryComparisonOperator.NotEqual) ||
                        filter.Value is not (string { Length: <= 4096 } or bool or int or long or Guid)))
                    throw new ArgumentException();
            }
            catch (ArgumentException)
            {
                return RefuseNativeQuery("NATIVE_QUERY_INVALID",
                    "Use bounded direct scalar equality or inequality predicates and one to 32 source fields.");
            }

            try
            {
                await using var lease = await NativeLease.OpenAsync(connection, cancellationToken).ConfigureAwait(false);
                var table = (await lease.TablesAsync(cancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(item => item.Name == sourceName && item.HasPrimaryKey);
                if (table == null)
                    return RefuseNativeQuery("NATIVE_QUERY_INVALID", "The source connection does not admit a keyed table with that name.");
                var columns = await lease.ColumnsAsync(table, cancellationToken).ConfigureAwait(false);
                var byName = columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
                var keys = columns.Where(column => column.KeyPosition > 0).OrderBy(column => column.KeyPosition).ToArray();
                if (keys.Length == 0 || requested.Any(field => !byName.ContainsKey(field)))
                    return RefuseNativeQuery("NATIVE_QUERY_INVALID", "The selected fields and primary key must exist in the admitted table.");
                var selected = requested.Select(field => byName[field]).ToArray();
                var predicates = new List<string>(filters.Count);
                await using var command = lease.Command("");
                for (var index = 0; index < filters.Count; index++)
                {
                    var filter = filters[index];
                    if (!byName.TryGetValue(filter.Field, out var column) || !MatchesVirtualScalar(column, filter.Value))
                        return RefuseNativeQuery("NATIVE_QUERY_INVALID", "A predicate differs from the source column's native domain.");
                    var identifier = "t." + Quote(column.Name);
                    var parameter = "p" + index;
                    var equal = filter.Operator == CosmicQueryComparisonOperator.Equal;
                    var text = filter.Value is string;
                    var operand = text ? identifier + " COLLATE \"C\"" : identifier;
                    var comparison = $"{operand} {(equal ? "=" : "<>")} @{parameter}";
                    predicates.Add(!equal && text ? $"({comparison} OR {identifier} IS NULL)" : comparison);
                    command.Parameters.AddWithValue(parameter, filter.Value);
                }

                var keyExpressions = keys.Select(column => "t." + Quote(column.Name)).ToArray();
                var inputs = keyExpressions.Select(expression => expression + "::text").Concat(selected.Select(Projection));
                var where = predicates.Count == 0 ? "" : " WHERE " + string.Join(" AND ", predicates);
                command.CommandText = $"SELECT {string.Join(", ", inputs)} " +
                    $"FROM {Quote(lease.Target.Schema)}.{Quote(table.Name)} AS t{where} " +
                    $"ORDER BY {string.Join(", ", keyExpressions)} LIMIT @take";
                command.Parameters.AddWithValue("take", limit);

                var records = new List<NativeRecord>(limit);
                var remaining = 1024 * 1024L;
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    // Import uses this same ordered primary-key text representation on the same session settings.
                    var key = ReadNativeKey(reader, keys.Length);
                    remaining -= Encoding.UTF8.GetByteCount(key);
                    var values = new Dictionary<string, object>(StringComparer.Ordinal);
                    for (var index = 0; index < selected.Length; index++)
                    {
                        var ordinal = keys.Length + index;
                        var value = reader.IsDBNull(ordinal) ? null : ToScalar(selected[index], reader.GetValue(ordinal));
                        remaining -= Encoding.UTF8.GetByteCount(selected[index].Name);
                        remaining -= value is string text ? Encoding.UTF8.GetByteCount(text) : 16;
                        values.Add(selected[index].Name, value!);
                    }
                    if (remaining < 0 || records.Count == limit)
                        return RefuseNativeQuery("NATIVE_QUERY_PAYLOAD_LIMIT", "The projected native rows exceed the output budget.");
                    records.Add(new NativeRecord(table.Name, key, values));
                }
                return new OASISResult<IReadOnlyList<NativeRecord>>(records.AsReadOnly()) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return RefuseNativeQuery("NATIVE_IMPORT_CONNECTION_REFUSED", "The named PostgreSQL connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                return RefuseNativeQuery("NATIVE_QUERY_FAILED", "The native PostgreSQL query failed.");
            }
        }

        private static bool MatchesVirtualScalar(NativeColumn column, object value) =>
            DeclaredScalarType(column.Type) == value.GetType();

        private static OASISResult<IReadOnlyList<NativeRecord>> RefuseNativeQuery(string code, string message) =>
            new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
