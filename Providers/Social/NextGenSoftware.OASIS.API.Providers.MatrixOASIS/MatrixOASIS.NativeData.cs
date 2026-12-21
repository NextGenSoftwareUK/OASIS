#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.MatrixOASIS;

public partial class MatrixOASIS : INativeDataQueryProvider
{
    private const string RoomMessageType = "m.room.message";
    private static readonly string MessageFilter = Uri.EscapeDataString("""{"types":["m.room.message"]}""");

    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.MatrixOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var (origin, _) = NativeMatrixConnection(connection);
        return origin.AbsoluteUri;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadMatrixAsync<IReadOnlyList<NativeDataSource>>(connection, async (http, token) =>
        {
            using var response = await GetMatrixAsync(http, "_matrix/client/v3/joined_rooms", token);
            var sources = response.RootElement.GetProperty("joined_rooms").EnumerateArray()
                .Select(value => value.GetString())
                .Select(room => IsMatrixRoomId(room)
                    ? new NativeDataSource(room!, "room messages")
                    : throw new InvalidDataException("The homeserver returned an invalid room ID."));
            return sources.DistinctBy(source => source.Name, StringComparer.Ordinal)
                .OrderBy(source => source.Name, StringComparer.Ordinal).ToArray();
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadMatrixAsync(connection, async (http, token) =>
        {
            if (!IsMatrixRoomId(sourceName) || pageSize is < 1 or > 1000 || continuationToken is { Length: > 4096 })
                throw new ArgumentException("Select a Matrix room, a valid continuation token and a page size from 1 to 1000.");

            var resource = "_matrix/client/v3/rooms/" + Uri.EscapeDataString(sourceName) +
                "/messages?dir=f&limit=" + pageSize.ToString(CultureInfo.InvariantCulture) + "&filter=" + MessageFilter;
            var cursors = new HashSet<string>(StringComparer.Ordinal);
            if (continuationToken != null)
                cursors.Add(continuationToken);

            do
            {
                var request = resource + (continuationToken == null ? "" : "&from=" + Uri.EscapeDataString(continuationToken));
                using var response = await GetMatrixAsync(http, request, token);
                var batch = response.RootElement;
                var records = batch.GetProperty("chunk").EnumerateArray()
                    .Where(item => item.GetProperty("type").GetString() == RoomMessageType)
                    .Select(item => ToMatrixRecord(sourceName, item)).ToArray();
                if (records.Length > pageSize || records.Select(record => record.NativeKey).Distinct().Count() != records.Length)
                    throw new InvalidDataException("The homeserver returned an invalid timeline page.");

                continuationToken = batch.TryGetProperty("end", out var end) ? end.GetString() : null;
                if (continuationToken is { Length: > 4096 } ||
                    (continuationToken != null && !cursors.Add(continuationToken)))
                    throw new InvalidDataException("The Matrix timeline cursor did not advance.");

                // Matrix allows empty filtered chunks before history ends; the import contract does not.
                if (records.Length > 0 || continuationToken == null)
                    return new NativeRecordPage(records, continuationToken);
            } while (true);
        }, cancellationToken);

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

    private static NativeRecord ToMatrixRecord(string room, JsonElement item)
    {
        var id = item.GetProperty("event_id").GetString();
        var sender = item.GetProperty("sender").GetString();
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(sender))
            throw new InvalidDataException("The homeserver returned a message without an event ID or sender.");

        var content = item.GetProperty("content");
        return new NativeRecord(room, id, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["sender"] = sender,
            ["originServerTimestamp"] = item.GetProperty("origin_server_ts").GetInt64(),
            ["messageType"] = content.TryGetProperty("msgtype", out var kind) ? kind.GetString()! : null!,
            ["body"] = content.TryGetProperty("body", out var body) ? body.GetString()! : null!,
            ["contentJson"] = content.GetRawText()
        });
    }

    private static async Task<JsonDocument> GetMatrixAsync(HttpClient http, string resource, CancellationToken token)
    {
        using var response = await http.GetAsync(resource, token);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
    }

    private static async Task<OASISResult<T>> ReadMatrixAsync<T>(NativeConnection? connection,
        Func<HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var (origin, accessToken) = NativeMatrixConnection(connection);
            using var http = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = origin,
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(http, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Matrix source read timed out.");
        }
        catch (Exception cause) when (cause is InvalidDataException or InvalidOperationException
                or HttpRequestException or JsonException or KeyNotFoundException or FormatException or ArgumentException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Matrix source could not be read.");
        }
    }

    private static (Uri Origin, string Token) NativeMatrixConnection(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Send a Matrix homeserver and an access token.");
        connection.RequireOnly("homeserver", "accessToken");
        if (!Uri.TryCreate(connection.Require("homeserver"), UriKind.Absolute, out var origin) ||
            (origin.Scheme != Uri.UriSchemeHttps && !(origin.Scheme == Uri.UriSchemeHttp && origin.IsLoopback && NativeConnectionGuard.AllowPrivate)) ||
            origin.UserInfo.Length > 0 || origin.Query.Length > 0 || origin.Fragment.Length > 0 || origin.AbsolutePath != "/")
            throw new NativeConnectionRefusedException("Supply the HTTPS origin of the Matrix homeserver.");

        var accessToken = connection.Require("accessToken");
        if (accessToken.Length > 4096 || accessToken.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
            throw new NativeConnectionRefusedException("The Matrix access token is invalid.");
        return (origin, accessToken);
    }

    private static bool IsMatrixRoomId(string? value) =>
        value is { Length: > 1 and <= 1024 } && value[0] == '!' &&
        !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character));

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
