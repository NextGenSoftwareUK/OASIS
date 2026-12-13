using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS
{
    public partial class PostgreSQLOASIS : INativeDataSchemaProvider
    {
        public async Task<OASISResult<NativeDataSchema>> DiscoverNativeSchemaAsync(string sourceName,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sourceName) || sourceName.Length > 1024 || sourceName.Any(char.IsControl))
                return RefuseSchema("NATIVE_SCHEMA_INVALID", "Select a bounded native PostgreSQL table name.");
            try
            {
                await using var lease = await NativeLease.OpenAsync(this, connection, cancellationToken).ConfigureAwait(false);
                var table = (await lease.TablesAsync(cancellationToken).ConfigureAwait(false))
                    .FirstOrDefault(candidate => candidate.Name == sourceName && candidate.HasPrimaryKey);
                if (table == null)
                    return RefuseSchema("NATIVE_SCHEMA_INVALID", "The source connection does not admit a keyed table with that name.");

                var columns = await lease.ColumnsAsync(table, cancellationToken).ConfigureAwait(false);
                if (columns.Count is < 1 or > 128 || !columns.Any(column => column.KeyPosition > 0))
                    return RefuseSchema("NATIVE_SCHEMA_UNSUPPORTED", "Schema discovery requires one to 128 columns and a primary key.");

                var fields = new NativeDataSchemaField[columns.Count];
                for (var index = 0; index < columns.Count; index++)
                {
                    var column = columns[index];
                    var type = DeclaredScalarType(column.Type);
                    if (type == null)
                        return RefuseSchema("NATIVE_SCHEMA_UNSUPPORTED", "The source contains a type without an exact normalized scalar contract.");
                    fields[index] = new NativeDataSchemaField(column.Name, type, !column.NotNull, column.KeyPosition > 0);
                }
                var schema = new NativeDataSchema(NativeDataProviderType, table.Name, "table", fields,
                    NativeDataSchemaEvidence.Declared, connectionIdentity: DescribeNativeConnection(connection));
                return new OASISResult<NativeDataSchema>(schema) { IsLoaded = true };
            }
            catch (NativeConnectionRefusedException)
            {
                return RefuseSchema("NATIVE_IMPORT_CONNECTION_REFUSED", "The named PostgreSQL connection cannot be used.");
            }
            catch (Exception cause) when (IsNativeFailure(cause))
            {
                return RefuseSchema("NATIVE_SCHEMA_READ_FAILED", "The native PostgreSQL schema query failed.");
            }
        }

        private static Type? DeclaredScalarType(string type) => type switch
        {
            "boolean" => typeof(bool),
            "smallint" or "integer" => typeof(int),
            "bigint" => typeof(long),
            "uuid" => typeof(Guid),
            "text" or "character varying" => typeof(string),
            _ when type.StartsWith("character varying(", StringComparison.Ordinal) => typeof(string),
            _ => null
        };

        private static OASISResult<NativeDataSchema> RefuseSchema(string code, string message) =>
            new OASISResult<NativeDataSchema> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
    }
}
