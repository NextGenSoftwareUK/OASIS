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
                using var command = upload.Connection.CreateCommand();
                command.CommandText = "SELECT column_name, data_type, is_nullable, numeric_precision " +
                    "FROM information_schema.columns WHERE table_schema = 'main' AND table_name = $table " +
                    "ORDER BY ordinal_position LIMIT 129";
                var table = command.CreateParameter();
                table.ParameterName = "table";
                table.Value = sourceName;
                command.Parameters.Add(table);

                var fields = new List<NativeDataSchemaField>();
                using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (fields.Count == 128)
                        return RefuseSchema("NATIVE_SCHEMA_UNSUPPORTED", "The DuckDB source has more than 128 fields.");
                    var name = reader.GetString(0);
                    var type = DeclaredDuckDbScalar(reader.GetString(1), reader.IsDBNull(3) ? null : Convert.ToInt32(reader.GetValue(3)));
                    var nullable = reader.GetString(2);
                    if (type == null || nullable is not ("YES" or "NO"))
                        return RefuseSchema("NATIVE_SCHEMA_UNSUPPORTED", "A DuckDB column has no exact declared scalar contract.");
                    fields.Add(new NativeDataSchemaField(name, type, nullable == "YES", keys.Contains(name)));
                }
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
