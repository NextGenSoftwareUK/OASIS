#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.NostrOASIS;

public partial class NostrOASIS : INativeDataQueryProvider
{
    private const string PublicNotesSource = "notes";

    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.NostrOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => ParseSource(connection).Relay.AbsoluteUri;
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadPublicNotesAsync<IReadOnlyList<NativeDataSource>>(connection, async (relay, ids, token) =>
        {
            var notes = await ReadSelectedNotesAsync(relay, ids, token);
            return new[] { new NativeDataSource(PublicNotesSource, "public kind-1 events", notes.Count) };
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadPublicNotesAsync(connection, async (relay, ids, token) =>
        {
            if (sourceName != PublicNotesSource || pageSize is < 1 or > 1000 ||
                (continuationToken != null && !ids.Contains(continuationToken, StringComparer.Ordinal)))
                throw new ArgumentException("Select the notes source and a valid page size and continuation token.");

            var pending = ids.Where(id => continuationToken == null || string.CompareOrdinal(id, continuationToken) > 0)
                .Take(pageSize + 1).ToArray();
            var selected = pending.Take(pageSize).ToArray();
            if (selected.Length == 0)
                return new NativeRecordPage(Array.Empty<NativeRecord>(), null);
            var notes = await ReadSelectedNotesAsync(relay, selected, token);
            var rows = selected.Select(id =>
            {
                var note = notes[id];
                return new NativeRecord(PublicNotesSource, id, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["id"] = id,
                    ["publicKey"] = note.PublicKey,
                    ["createdAtUnixSeconds"] = note.CreatedAt,
                    ["content"] = note.Content,
                    ["tagsJson"] = note.TagsJson,
                    ["signature"] = note.Signature
                });
            }).ToArray();
            return new NativeRecordPage(rows, pending.Length > selected.Length ? selected[^1] : null);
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

    private static async Task<IReadOnlyDictionary<string, NostrVerifiedPublicEvent>> ReadSelectedNotesAsync(
        Uri relay, string[] ids, CancellationToken token)
    {
        var fetched = await NostrPublicRelayRead.ReadAsync(relay, ids, token);
        var wanted = ids.ToHashSet(StringComparer.Ordinal);
        var verified = new Dictionary<string, NostrVerifiedPublicEvent>(StringComparer.Ordinal);
        foreach (var raw in fetched)
        {
            var note = NostrPublicEventVerification.Parse(raw);
            if (!wanted.Contains(note.Id) || !verified.TryAdd(note.Id, note))
                throw new InvalidDataException("The relay returned an unexpected or duplicate event.");
        }
        if (verified.Count != wanted.Count)
            throw new InvalidDataException("The relay did not return every selected note.");
        return verified;
    }

    private static async Task<OASISResult<T>> ReadPublicNotesAsync<T>(NativeConnection? connection,
        Func<Uri, string[], CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var (relay, ids) = ParseSource(connection);
            return new OASISResult<T>(await read(relay, ids, cancellationToken)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (ArgumentException cause)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Nostr relay read timed out.");
        }
        catch (Exception cause) when (cause is InvalidDataException or InvalidOperationException
                or HttpRequestException or JsonException or WebSocketException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The relay did not return the complete set of verified public notes.");
        }
    }

    private static (Uri Relay, string[] Ids) ParseSource(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Send a Nostr relay URL and the IDs of the public notes to read.");

        connection.RequireOnly("relayUrl", "eventIds");
        if (!Uri.TryCreate(connection.Require("relayUrl"), UriKind.Absolute, out var relay) ||
            (relay.Scheme != "wss" && !(relay.Scheme == "ws" && relay.IsLoopback && NativeConnectionGuard.AllowPrivate)) ||
            !string.IsNullOrEmpty(relay.UserInfo) || !string.IsNullOrEmpty(relay.Query) ||
            !string.IsNullOrEmpty(relay.Fragment))
            throw new NativeConnectionRefusedException("Supply a Nostr wss:// relay URL without embedded credentials or query settings.");

        var ids = connection.Require("eventIds").Split(',', StringSplitOptions.TrimEntries);
        if (ids.Length is < 1 or > 8 || ids.Any(id => id.Length != 64 ||
                id.Any(character => character is not (>= 'a' and <= 'f' or >= '0' and <= '9'))) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new NativeConnectionRefusedException("Supply one to eight distinct lowercase 64-hex Nostr event IDs.");
        Array.Sort(ids, StringComparer.Ordinal);
        return (relay, ids);
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
