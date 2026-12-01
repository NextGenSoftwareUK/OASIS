using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DuckDB.NET.Data;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DuckDBOASIS
{
    /// <summary>
    /// Reads tables from a DuckDB database file supplied by the person importing (<c>fileName</c> and <c>fileBase64</c>) so
    /// NativeDataImportManager can holonize them. The upload is written to a private temporary file, opened read-only with
    /// external access and extension loading disabled, and deleted after the call. Only base tables are listed: views and
    /// macros in a crafted file are never evaluated. Rows page in rowid order; a declared primary key is the native key.
    /// </summary>
    public partial class DuckDBOASIS : INativeDataImportProvider
    {
        private static readonly string[] NativeConnectionSettings = { "fileName", "fileBase64" };

        public ProviderType NativeDataProviderType => Core.Enums.ProviderType.DuckDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null;
            connection.RequireOnly(NativeConnectionSettings);
            return "duckdb-file:" + NativeFileName(connection);
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                using var upload = await OpenNativeUploadAsync(connection, cancellationToken);
                var sources = new List<NativeDataSource>();
                foreach (var table in await NativeTablesAsync(upload.Connection, cancellationToken))
                {
                    using var count = upload.Connection.CreateCommand();
                    count.CommandText = $"SELECT COUNT(*) FROM main.{QuoteNative(table)}";
                    sources.Add(new NativeDataSource(table, "table",
                        Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture)));
                }
                result.Result = sources;
                result.Message = $"{sources.Count} tables in the DuckDB database.";
            }
            catch (NativeConnectionRefusedException cause) { Refused(result, cause); }
            catch (Exception cause) when (cause is DbException or InvalidOperationException or IOException)
            {
                OASISErrorHandling.HandleError(ref result, "Listing DuckDB tables failed.", cause);
                result.ErrorCode = "NATIVE_IMPORT_LIST_FAILED";
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null, CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var after = continuationToken == null ? -1L : long.Parse(continuationToken, CultureInfo.InvariantCulture);
                using var upload = await OpenNativeUploadAsync(connection, cancellationToken);
                if (!(await NativeTablesAsync(upload.Connection, cancellationToken)).Contains(sourceName, StringComparer.Ordinal))
                    throw new ArgumentException($"'{sourceName}' is not a table in the DuckDB database.");
                var keyColumns = await NativePrimaryKeyAsync(upload.Connection, sourceName, cancellationToken);

                using var command = upload.Connection.CreateCommand();
                // Both values are bounded numbers produced here, never caller text.
                command.CommandText = $"SELECT rowid, * FROM main.{QuoteNative(sourceName)} WHERE rowid > {after.ToString(CultureInfo.InvariantCulture)} " +
                    $"ORDER BY rowid LIMIT {((long)pageSize + 1).ToString(CultureInfo.InvariantCulture)}";
                var records = new List<NativeRecord>();
                var lastRowId = 0L;
                var more = false;
                using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        if (records.Count == pageSize) { more = true; break; }
                        lastRowId = Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture);
                        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
                        for (var column = 1; column < reader.FieldCount; column++)
                            fields[reader.GetName(column)] = ToNativeScalar(reader.IsDBNull(column) ? null : reader.GetValue(column));
                        var key = keyColumns.Count == 0
                            ? "rowid:" + lastRowId.ToString(CultureInfo.InvariantCulture)
                            : JsonSerializer.Serialize(keyColumns.Select(name => fields[name]));
                        records.Add(new NativeRecord(sourceName, key, fields));
                    }
                }
                result.Result = new NativeRecordPage(records, more ? lastRowId.ToString(CultureInfo.InvariantCulture) : null);
            }
            catch (NativeConnectionRefusedException cause) { Refused(result, cause); }
            catch (Exception cause) when (cause is DbException or InvalidOperationException or ArgumentException or FormatException or IOException)
            {
                OASISErrorHandling.HandleError(ref result, $"Reading DuckDB table '{sourceName}' failed.", cause);
                result.ErrorCode = "NATIVE_IMPORT_READ_FAILED";
            }
            return result;
        }

        private static void Refused<T>(OASISResult<T> result, NativeConnectionRefusedException cause)
        {
            result.IsError = true;
            result.ErrorCount++;
            result.Message = cause.Message;
            result.ErrorCode = "NATIVE_IMPORT_CONNECTION_REFUSED";
        }

        private sealed class NativeUpload(DuckDBConnection connection, string directory) : IDisposable
        {
            public DuckDBConnection Connection { get; } = connection;

            public void Dispose()
            {
                Connection.Dispose();
                try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
            }
        }

        private static async Task<NativeUpload> OpenNativeUploadAsync(NativeConnection supplied, CancellationToken cancellationToken)
        {
            if (supplied == null)
                throw new NativeConnectionRefusedException("Send the DuckDB database file as a connection (fileName and fileBase64).");
            supplied.RequireOnly(NativeConnectionSettings);
            NativeFileName(supplied);
            byte[] bytes;
            try { bytes = Convert.FromBase64String(supplied.Require("fileBase64")); }
            catch (FormatException) { throw new NativeConnectionRefusedException("'fileBase64' is not valid base64."); }
            // One DNA upload limit covers uploaded database files (OASIS.NativeImport.MaximumSqliteUploadMegabytes).
            var maximum = NativeImportOptions.MegabytesToBytes(NativeImportOptions.Current.MaximumSqliteUploadMegabytes,
                nameof(NativeImportSettings.MaximumSqliteUploadMegabytes));
            if (bytes.Length > maximum)
                throw new NativeConnectionRefusedException($"The DuckDB file is {bytes.Length} bytes; the limit is {maximum}.");
            // A DuckDB file carries the magic "DUCK" after its 8-byte header checksum.
            if (bytes.Length < 12 || bytes[8] != 'D' || bytes[9] != 'U' || bytes[10] != 'C' || bytes[11] != 'K')
                throw new NativeConnectionRefusedException("The upload is not a DuckDB database file.");

            var directory = Directory.CreateTempSubdirectory("oasis-native-duckdb-").FullName;
            var path = Path.Combine(directory, "upload.duckdb");
            DuckDBConnection connection = null;
            try
            {
                await File.WriteAllBytesAsync(path, bytes, cancellationToken);
                connection = new DuckDBConnection($"Data Source={path};ACCESS_MODE=READ_ONLY;enable_external_access=false;" +
                    "autoload_known_extensions=false;autoinstall_known_extensions=false");
                await connection.OpenAsync(cancellationToken);
                return new NativeUpload(connection, directory);
            }
            catch (Exception cause)
            {
                connection?.Dispose();
                try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
                if (cause is DbException) throw new NativeConnectionRefusedException("The DuckDB file could not be opened read-only.");
                throw;
            }
        }

        private static string NativeFileName(NativeConnection supplied)
        {
            var name = supplied.Require("fileName");
            if (name.Length > 128 || name.Any(c => char.IsControl(c) || c == '/' || c == '\\'))
                throw new NativeConnectionRefusedException("'fileName' must be a plain file name of at most 128 characters.");
            return name;
        }

        private static async Task<List<string>> NativeTablesAsync(DuckDBConnection connection, CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT table_name FROM information_schema.tables " +
                "WHERE table_schema = 'main' AND table_type = 'BASE TABLE' ORDER BY table_name";
            var tables = new List<string>();
            using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) tables.Add(reader.GetString(0));
            return tables;
        }

        private static async Task<IReadOnlyList<string>> NativePrimaryKeyAsync(DuckDBConnection connection, string table,
            CancellationToken cancellationToken)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT unnest(constraint_column_names) FROM duckdb_constraints() " +
                $"WHERE schema_name = 'main' AND table_name = '{table.Replace("'", "''")}' AND constraint_type = 'PRIMARY KEY'";
            var columns = new List<string>();
            using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) columns.Add(reader.GetString(0));
            return columns;
        }

        private static string QuoteNative(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier)) throw new ArgumentException("A table name is required.");
            return "\"" + identifier.Replace("\"", "\"\"") + "\"";
        }

        // Only the scalar types the shared record mapper accepts; wider numbers stay exact as text.
        private static object ToNativeScalar(object value) => value switch
        {
            null or DBNull => null,
            string or bool or int or long or double or decimal or DateTime or Guid => value,
            sbyte or byte or short or ushort => Convert.ToInt32(value, CultureInfo.InvariantCulture),
            uint number => (long)number,
            ulong or BigInteger => Convert.ToString(value, CultureInfo.InvariantCulture),
            float number => (double)number,
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeOnly time => time.ToString("HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
            DateTimeOffset moment => moment.UtcDateTime,
            Stream stream => Base64(stream),
            byte[] bytes => Convert.ToBase64String(bytes),
            System.Collections.IEnumerable nested => JsonSerializer.Serialize<object>(nested),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };

        private static string Base64(Stream stream)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return Convert.ToBase64String(copy.ToArray());
        }
    }
}
