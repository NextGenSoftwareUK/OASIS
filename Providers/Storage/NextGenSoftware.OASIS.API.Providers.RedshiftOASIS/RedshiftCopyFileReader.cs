#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.RedshiftOASIS;

/// <summary>Reads an uploaded file in Redshift COPY's default pipe-delimited text format.</summary>
public sealed class RedshiftCopyFileReader : INativeDataQueryProvider
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex Identifier = new(@"^[A-Za-z_][A-Za-z0-9_]{0,126}$", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Types = new(StringComparer.Ordinal)
    {
        "text", "smallint", "integer", "bigint", "decimal", "boolean", "date", "timestamp"
    };

    public ProviderType NativeDataProviderType => ProviderType.RedshiftOASIS;

    public string DescribeNativeConnection(NativeConnection connection) => Parse(connection, default).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var data = Parse(connection, cancellationToken);
            return Task.FromResult(new OASISResult<IReadOnlyList<NativeDataSource>>(
                [new NativeDataSource(data.Table, "Redshift COPY text", data.Records.Count)]) { IsLoaded = true });
        }
        catch (Exception cause) when (IsFileFailure(cause))
        {
            return Task.FromResult(Refused<IReadOnlyList<NativeDataSource>>(cause, "NATIVE_IMPORT_LIST_FAILED"));
        }
    }

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            if (pageSize is < 1 or > 1000)
                throw new NativeConnectionRefusedException("Use a page size from one to 1000.");
            var data = Parse(connection, cancellationToken);
            if (!string.Equals(data.Table, sourceName, StringComparison.Ordinal))
                throw new NativeConnectionRefusedException("Select the application table declared for the COPY file.");
            return Task.FromResult(Page(data, continuationToken, pageSize));
        }
        catch (Exception cause) when (IsFileFailure(cause))
        {
            return Task.FromResult(Refused<NativeRecordPage>(cause, "NATIVE_IMPORT_READ_FAILED"));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => QueryNativeRecordsAsync(
            sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit, connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches), fields,
                limit, connection, cancellationToken);
        }
        catch (ArgumentException cause)
        {
            return Task.FromResult(Refused<IReadOnlyList<NativeRecord>>(cause, "NATIVE_QUERY_INVALID"));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static OASISResult<NativeRecordPage> Page(CopySource data, string? cursor, int pageSize)
    {
        var offset = NativeJsonFile.Offset(cursor, data.Scope);
        if (cursor != null && offset >= data.Records.Count)
            throw new NativeConnectionRefusedException("The cursor is beyond the COPY file.");
        var count = Math.Min(pageSize, data.Records.Count - offset);
        var nextOffset = offset + count;
        var next = nextOffset < data.Records.Count ? FormattableString.Invariant($"{data.Scope}:{nextOffset}") : null;
        return new OASISResult<NativeRecordPage>(new NativeRecordPage(data.Records.GetRange(offset, count), next!))
        {
            IsLoaded = true
        };
    }

    private static CopySource Parse(NativeConnection? connection, CancellationToken token)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Upload a Redshift COPY file and its column definitions.");
        connection.RequireOnly("fileBase64", "table", "columns", "keyColumn");
        var table = connection.Require("table");
        var key = connection.Require("keyColumn");
        if (!Identifier.IsMatch(table) || !Identifier.IsMatch(key) || table.StartsWith("oasis_", StringComparison.OrdinalIgnoreCase))
            throw new NativeConnectionRefusedException("Provide an application table and key column identifier.");
        var columns = ParseColumns(connection.Require("columns"));
        var keyIndex = Array.FindIndex(columns, column => column.Name == key);
        if (keyIndex < 0 || columns[keyIndex].Type is not ("text" or "smallint" or "integer" or "bigint"))
            throw new NativeConnectionRefusedException("Select a declared text or integer column as the stable key.");

        var encoded = connection.Require("fileBase64");
        NativeJsonFile.ValidateSize(encoded);
        var bytes = Convert.FromBase64String(encoded);
        if (bytes.Length is 0 or > NativeJsonFile.MaximumBytes)
            throw new InvalidDataException("The COPY file must contain up to 512 KiB of UTF-8 text.");
        var identity = $"redshift-copy://{table}/{key}/{string.Join(",", columns.Select(column => $"{column.Name}:{column.Type}"))}";
        var scope = NativeJsonFile.Scope(identity, bytes);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var records = new List<NativeRecord>();
        using var input = new StringReader(StrictUtf8.GetString(bytes));
        while (input.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            if (records.Count == NativeJsonFile.MaximumRecords)
                throw new InvalidDataException("The COPY file exceeds 5,000 records.");
            var values = line.Split('|');
            if (values.Length != columns.Length)
                throw new InvalidDataException("A COPY row does not match the declared column count.");
            var fields = new Dictionary<string, object>(columns.Length, StringComparer.Ordinal);
            for (var i = 0; i < values.Length; i++)
                fields.Add(columns[i].Name, ConvertField(values[i], columns[i].Type)!);
            var recordKey = fields[key] is { } value && !string.Equals(value as string, string.Empty, StringComparison.Ordinal)
                ? JsonSerializer.Serialize(value) : null;
            if (recordKey == null || !keys.Add(recordKey))
                throw new InvalidDataException("The declared COPY key must be unique and non-empty in every row.");
            records.Add(new NativeRecord(table, recordKey, fields));
        }
        return new CopySource(table, identity, scope, records);
    }

    private static Column[] ParseColumns(string json)
    {
        if (json.Length > 16 * 1024 || JsonSerializer.Deserialize<string[]>(json) is not { Length: >= 1 and <= 64 } declarations)
            throw new NativeConnectionRefusedException("Provide one to 64 column definitions as a JSON array of name:type strings.");
        var columns = new List<Column>(declarations.Length);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in declarations)
        {
            var parts = declaration?.Split(':') ?? [];
            if (parts.Length != 2 || !Identifier.IsMatch(parts[0]) || !Types.Contains(parts[1]) || !names.Add(parts[0]))
                throw new NativeConnectionRefusedException("Use unique column names and supported Redshift COPY scalar types.");
            columns.Add(new Column(parts[0], parts[1]));
        }
        return columns.ToArray();
    }

    private static object? ConvertField(string value, string type)
    {
        if (value.Contains('\0'))
            throw new InvalidDataException("COPY fields may not contain NUL characters.");
        if (value == @"\N" || value.Length == 0 && type != "text")
            return null;
        const NumberStyles integer = NumberStyles.AllowLeadingSign;
        var culture = CultureInfo.InvariantCulture;
        return type switch
        {
            "text" => value,
            "smallint" when short.TryParse(value, integer, culture, out var small) => (long)small,
            "integer" when int.TryParse(value, integer, culture, out var normal) => (long)normal,
            "bigint" when long.TryParse(value, integer, culture, out var large) => large,
            "decimal" when decimal.TryParse(value, integer | NumberStyles.AllowDecimalPoint, culture, out var amount) => amount,
            "boolean" when value is "true" or "t" or "1" => true,
            "boolean" when value is "false" or "f" or "0" => false,
            "date" when DateTime.TryParseExact(value, "yyyy-MM-dd", culture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date) => date,
            "timestamp" when DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss", culture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time) => time,
            _ => throw new InvalidDataException("A COPY field cannot be read as its declared scalar type.")
        };
    }

    private static bool IsFileFailure(Exception cause) => cause is NativeConnectionRefusedException
        or ArgumentException or InvalidDataException or JsonException or FormatException;

    private static OASISResult<T> Refused<T>(Exception cause, string code) => new()
    {
        IsError = true,
        ErrorCount = 1,
        ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code,
        Message = cause is NativeConnectionRefusedException ? cause.Message : "The Redshift COPY file or selection is invalid."
    };

    private sealed record Column(string Name, string Type);
    private sealed record CopySource(string Table, string Identity, string Scope, List<NativeRecord> Records);
}
