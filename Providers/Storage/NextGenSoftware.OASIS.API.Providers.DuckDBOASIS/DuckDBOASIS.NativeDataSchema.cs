using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DuckDBOASIS
{
    public partial class DuckDBOASIS : INativeDataSchemaProvider
    {
        public async Task<OASISResult<NativeDataSchema>> DiscoverNativeSchemaAsync(string sourceName,
            NativeConnection connection = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > 1024 || sourceName.Any(char.IsControl))
                return RefuseSchema("NATIVE_SCHEMA_INVALID", "Select a bounded DuckDB table name.");
            try
            {
                using var upload = await OpenNativeUploadAsync(connection, cancellationToken).ConfigureAwait(false);
                var tables = await NativeTablesAsync(upload.Connection, cancellationToken).ConfigureAwait(false);
                if (!tables.Contains(sourceName, StringComparer.Ordinal))
                    return RefuseSchema("NATIVE_SCHEMA_INVALID", "The uploaded file does not admit a base table with that name.");
                var keys = (await NativePrimaryKeyAsync(upload.Connection, sourceName, cancellationToken).ConfigureAwait(false))
                    .ToHashSet(StringComparer.Ordinal);
                var columns = await NativeColumnsAsync(upload.Connection, sourceName, cancellationToken).ConfigureAwait(false);
                if (columns.Count is < 1 or > 128 || columns.Any(column => column.ValueType == null))
                    return RefuseSchema("NATIVE_SCHEMA_UNSUPPORTED", "Schema requires one to 128 fields with exact declared scalar types.");
                var fields = columns.Select(column =>
                    new NativeDataSchemaField(column.Name, column.ValueType, column.Nullable, keys.Contains(column.Name)));
                var schema = new NativeDataSchema(NativeDataProviderType, sourceName, "table", fields,
                    NativeDataSchemaEvidence.Declared, connectionIdentity: DescribeNativeConnection(connection));
                return new OASISResult<NativeDataSchema>(schema) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException cause)
            {
                var refused = new OASISResult<NativeDataSchema>();
                Refused(refused, cause);
                return refused;
            }
            catch (Exception cause) when (cause is DbException or InvalidOperationException or ArgumentException or IOException)
            {
                return RefuseSchema("NATIVE_SCHEMA_READ_FAILED", "Reading the uploaded DuckDB schema failed.");
            }
        }

        private sealed record NativeColumn(string Name, Type ValueType, bool Nullable);

        private static async Task<IReadOnlyList<NativeColumn>> NativeColumnsAsync(DbConnection connection, string sourceName,
            CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT column_name, data_type, is_nullable, numeric_precision " +
                "FROM information_schema.columns WHERE table_schema = 'main' AND table_name = $table " +
                "ORDER BY ordinal_position LIMIT 129";
            AddVirtualParameter(command, "table", sourceName);
            var columns = new List<NativeColumn>();
            using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var nullability = reader.GetString(2);
                var type = nullability is "YES" or "NO"
                    ? DeclaredDuckDbScalar(reader.GetString(1), reader.IsDBNull(3) ? null : Convert.ToInt32(reader.GetValue(3)))
                    : null;
                columns.Add(new NativeColumn(reader.GetString(0), type, nullability == "YES"));
            }
            return columns;
        }

        private static Type DeclaredDuckDbScalar(string type, int? precision) => type switch
        {
            "VARCHAR" => typeof(string),
            "BOOLEAN" => typeof(bool),
            "TINYINT" or "UTINYINT" or "SMALLINT" or "USMALLINT" or "INTEGER" => typeof(int),
            "UINTEGER" or "BIGINT" => typeof(long),
            "UUID" => typeof(Guid),
            _ when type.StartsWith("DECIMAL(", StringComparison.Ordinal) && precision is >= 1 and <= 28 => typeof(decimal),
            _ => null
        };

        private static OASISResult<NativeDataSchema> RefuseSchema(string code, string message) =>
            new OASISResult<NativeDataSchema> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
