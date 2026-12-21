#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DatabricksOASIS;

/// <summary>Reads ordered cell source from a caller’s Databricks Workspace SOURCE export.</summary>
public sealed class DatabricksNativeNotebookReader : INativeDataQueryProvider
{
    private const string Source = "databricks-notebook-cells";

    public ProviderType NativeDataProviderType => ProviderType.DatabricksOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Capture(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run<IReadOnlyList<NativeDataSource>>(connection, settings =>
        {
            ParseCells(settings, DecodeSource(settings.Encoded), cancellationToken);
            return [new NativeDataSource(Source, "Ordered cells in a Databricks Workspace SOURCE notebook")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        Run(connection, settings =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Databricks notebook cell source and a page size from 1 to 1000.");
            var bytes = DecodeSource(settings.Encoded);
            var scope = NativeJsonFile.Scope(settings.Identity, bytes);
            var offset = NativeJsonFile.Offset(continuationToken, scope);
            var records = ParseCells(settings, bytes, cancellationToken);
            if (offset != 0 && offset >= records.Count)
                throw new ArgumentException("The cursor is beyond the end of this notebook.");
            var end = Math.Min(records.Count, offset + pageSize);
            return new NativeRecordPage(records.GetRange(offset, end - offset),
                end < records.Count ? FormattableString.Invariant($"{scope}:{end}") : null);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit,
            connection, cancellationToken);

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
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID",
                "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static List<NativeRecord> ParseCells(Selection settings, byte[] bytes, CancellationToken token)
    {
        var source = new UTF8Encoding(false, true).GetString(bytes);
        using var lines = new StringReader(source);
        var header = lines.ReadLine()?.TrimStart('\uFEFF');
        if (header != settings.Comment + " Databricks notebook source")
            throw new InvalidDataException("Expected the Databricks SOURCE notebook header for the selected language.");

        var records = new List<NativeRecord>();
        var cell = new StringBuilder();
        var delimiter = settings.Comment + " COMMAND ----------";
        while (lines.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            if (line.TrimEnd(' ', '\t') == delimiter)
            {
                AddCell(settings, records, cell);
                cell.Clear();
            }
            else
                cell.Append(line).Append('\n');
        }
        AddCell(settings, records, cell);
        return records;
    }

    private static void AddCell(Selection settings, List<NativeRecord> records, StringBuilder cell)
    {
        var content = cell.ToString().Trim('\n');
        if (string.IsNullOrWhiteSpace(content))
            return;
        if (records.Count == NativeJsonFile.MaximumRecords)
            throw new InvalidDataException("The Databricks notebook contains too many cells.");
        using var lines = new StringReader(content);
        string? first;
        do
        {
            first = lines.ReadLine();
        } while (first is not null && string.IsNullOrWhiteSpace(first));
        var magicPrefix = settings.Comment + " MAGIC %";
        string? magic = null;
        if (first?.StartsWith(magicPrefix, StringComparison.Ordinal) == true)
        {
            var word = first[magicPrefix.Length..].Split([' ', '\t'], 2)[0];
            if (word.Length > 0 && word.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-'))
                magic = word;
        }

        var key = records.Count.ToString(CultureInfo.InvariantCulture);
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = "Cell " + key,
            ["DatabricksNotebookId"] = settings.NotebookId,
            ["DatabricksNotebookLanguage"] = settings.Language,
            ["DatabricksCellOrder"] = (long)records.Count,
            ["DatabricksCellKind"] = magic is null ? "source" : "magic",
            ["DatabricksCellSource"] = content
        };
        if (magic is not null)
            fields["DatabricksCellMagic"] = magic;
        records.Add(new NativeRecord(Source, key, fields));
    }

    private static byte[] DecodeSource(string encoded)
    {
        var bytes = Convert.FromBase64String(encoded);
        if (bytes.Length is 0 or > NativeJsonFile.MaximumBytes)
            throw new InvalidDataException("The SOURCE notebook must contain up to 512 KiB of UTF-8 text.");
        return bytes;
    }

    private static bool ValidIdentity(string? text) => text is { Length: > 0 and <= 200 }
        && !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl);

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send the notebook ID, language and Base64 SOURCE export.");
        connection.RequireOnly("notebookId", "language", "sourceBase64");
        var id = connection.Require("notebookId");
        if (!ValidIdentity(id))
            throw new NativeConnectionRefusedException("Send a valid Databricks notebook identifier.");
        var language = connection.Require("language").ToLowerInvariant();
        var comment = language switch
        {
            "python" or "r" => "#",
            "sql" => "--",
            "scala" => "//",
            _ => throw new NativeConnectionRefusedException("Select Python, SQL, Scala or R for the SOURCE notebook.")
        };
        var encoded = connection.Require("sourceBase64");
        NativeJsonFile.ValidateSize(encoded);
        return new Selection(id, language, comment, encoded);
    }

    private static Task<OASISResult<T>> Run<T>(NativeConnection? connection, Func<Selection, T> read, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new OASISResult<T>(read(Capture(connection))) { IsLoaded = true });
        }
        catch (NativeConnectionRefusedException error)
        {
            return Task.FromResult(Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message));
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or
            FormatException or KeyNotFoundException)
        {
            return Task.FromResult(Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Databricks notebook or cursor is invalid."));
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string NotebookId, string Language, string Comment, string Encoded)
    {
        internal string Identity => "databricks-source:" + Language + ":" + Uri.EscapeDataString(NotebookId);
    }

}
