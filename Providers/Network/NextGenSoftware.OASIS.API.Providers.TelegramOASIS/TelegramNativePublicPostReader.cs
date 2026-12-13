#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS;

/// <summary>Reads publication metadata for caller-selected public Telegram posts.</summary>
public sealed class TelegramNativePublicPostReader : INativeDataQueryProvider
{
    internal const string Source = TelegramPublicPostQuerySource.Source;
    public ProviderType NativeDataProviderType => ProviderType.TelegramOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return TelegramPublicPostQuerySource.Origin;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await TelegramPublicPostQuerySource.ReadNativePostAsync(reader, settings.Channel, settings.PostIds[0], token);
            return [new NativeDataSource(Source, "Telegram public post publication metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Telegram public post source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.PostIds.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var id in settings.PostIds[start..end])
                records.Add(await TelegramPublicPostQuerySource.ReadNativePostAsync(reader, settings.Channel, id, token));
            var next = end < settings.PostIds.Length ? settings.Scope + ":" + Number(end) : null;
            return new NativeRecordPage(records, next);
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
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var reader = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 256 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Telegram public post read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or RegexMatchTimeoutException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Telegram public post could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide a public Telegram channel and exact post IDs.");
        connection.RequireOnly("channel", "postIds");
        var channel = connection.Require("channel").ToLowerInvariant();
        var raw = connection.Require("postIds");
        if (channel.Length is < 4 or > 32 || !char.IsAsciiLetter(channel[0]) ||
            channel.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            throw new NativeConnectionRefusedException("Provide a public Telegram channel name.");
        if (raw.Length > 168)
            throw new NativeConnectionRefusedException("Provide up to eight positive Telegram post IDs.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Provide up to eight positive Telegram post IDs.");
        var ids = new ulong[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            if (!ulong.TryParse(entries[index], NumberStyles.None, CultureInfo.InvariantCulture, out ids[index]) || ids[index] == 0)
                throw new NativeConnectionRefusedException("Post IDs must be positive decimal numbers.");
        }
        if (ids.Distinct().Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose distinct Telegram post IDs.");
        Array.Sort(ids);
        var posts = ids.Select(id => id.ToString(CultureInfo.InvariantCulture)).ToArray();
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(channel + ":" + string.Join(",", posts))));
        return new Settings(channel, posts, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string Channel, string[] PostIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= PostIds.Length)
                throw new ArgumentException("The Telegram post cursor does not belong to this source selection.");
            return offset;
        }
    }
}
