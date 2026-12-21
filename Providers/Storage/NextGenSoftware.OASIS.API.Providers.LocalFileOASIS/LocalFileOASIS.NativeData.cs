using System.Globalization;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;

public partial class LocalFileOASIS : INativeDataQueryProvider
{
    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.LocalFileOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => "local-json:" + NativeFileName(connection);

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(ReadUpload(connection, cancellationToken,
            (name, rows) => (IReadOnlyList<NativeDataSource>)[new(name, "json", rows.Count)]));

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(ReadUpload(connection, cancellationToken, (name, rows) =>
        {
            if (sourceName != name || pageSize < 1)
                throw new ArgumentException("Select the uploaded file as the source and a positive page size.");

            var offset = 0;
            if (continuationToken != null &&
                (!int.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > rows.Count))
                throw new ArgumentException("Invalid LocalFile continuation token.");

            var count = Math.Min(pageSize, rows.Count - offset);
            var records = new List<NativeRecord>(count);
            for (var i = offset; i < offset + count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (key, row) = rows[i];
                var fields = row.EnumerateObject().ToDictionary(field => field.Name, field => Scalar(field.Value), StringComparer.Ordinal);
                records.Add(new NativeRecord(name, key, fields!));
            }
            var end = offset + count;
            return new NativeRecordPage(records, end < rows.Count ? end.ToString(CultureInfo.InvariantCulture) : null);
        }));

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
            fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                fields, limit, connection, cancellationToken);
        }
        catch (ArgumentException)
        {
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static OASISResult<T> ReadUpload<T>(NativeConnection? connection, CancellationToken cancellationToken,
        Func<string, List<(string Key, JsonElement Row)>, T> read)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var name = NativeFileName(connection);
            var encoded = connection!.Require("fileBase64");
            var maximum = NativeImportOptions.MegabytesToBytes(NativeImportOptions.Current.MaximumSqliteUploadMegabytes,
                nameof(NativeImportSettings.MaximumSqliteUploadMegabytes));
            if (encoded.Length > 4 * (((long)maximum + 2) / 3))
                throw new NativeConnectionRefusedException("The JSON upload exceeds the configured file upload limit.");

            byte[] bytes;
            try { bytes = Convert.FromBase64String(encoded); }
            catch (FormatException) { throw new NativeConnectionRefusedException("'fileBase64' is not valid base64."); }
            if (bytes.Length > maximum)
                throw new NativeConnectionRefusedException("The JSON upload exceeds the configured file upload limit.");

            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                throw new NativeConnectionRefusedException("The JSON file must contain an array of objects.");

            var keys = new HashSet<string>(StringComparer.Ordinal);
            var rows = new List<(string, JsonElement)>();
            foreach (var row in document.RootElement.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (row.ValueKind != JsonValueKind.Object ||
                    !row.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
                    id.GetString() is not { } key || string.IsNullOrWhiteSpace(key) || !keys.Add(key))
                    throw new NativeConnectionRefusedException("Each JSON record must have a unique, nonempty string 'id'.");

                var names = new HashSet<string>(StringComparer.Ordinal);
                if (row.EnumerateObject().Any(field => !names.Add(field.Name)))
                    throw new NativeConnectionRefusedException("Each JSON record must have unique field names.");

                rows.Add((key, row));
            }
            return new OASISResult<T>(read(name, rows)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (JsonException)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", "The upload is not a valid UTF-8 JSON file.");
        }
        catch (ArgumentException cause)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", cause.Message);
        }
    }

    private static string NativeFileName(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Send a JSON file as a connection (fileName and fileBase64).");

        connection.RequireOnly("fileName", "fileBase64");
        var name = connection.Require("fileName");
        if (name.Length > 128 || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
            name.Any(c => char.IsControl(c) || c is '/' or '\\' or ':'))
            throw new NativeConnectionRefusedException("'fileName' must be a plain JSON file name of at most 128 characters.");
        return name;
    }

    private static object? Scalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        _ => value.GetRawText()
    };

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
