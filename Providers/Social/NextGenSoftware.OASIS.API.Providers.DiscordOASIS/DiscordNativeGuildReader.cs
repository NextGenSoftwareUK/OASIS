#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DiscordOASIS;

/// <summary>Reads public Discord guild metadata through caller-supplied invites.</summary>
public sealed class DiscordNativeGuildReader : INativeDataQueryProvider
{
    private const string Source = "discord-public-guild";
    private const int MaxInvites = 3;
    private static readonly Uri Endpoint = new("https://discord.com/api/v10/invites/");
    public ProviderType NativeDataProviderType => ProviderType.DiscordOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadGuildAsync(client, settings.Invites[0], token);
            return [new NativeDataSource(Source, "public Discord guilds")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Discord public guilds source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Invites.Length, start + Math.Min(pageSize, 4));
            var records = new List<NativeRecord>(end - start);
            for (var index = start; index < end; index++)
                records.Add(await ReadGuildAsync(client, settings.Invites[index], token));
            var next = end < settings.Invites.Length ? settings.Scope + ":" + Number(end) : null;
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

    private static Task<NativeRecord> ReadGuildAsync(HttpClient client, GuildInvite selection, CancellationToken token) =>
        DiscordPublicGuildQuerySource.GuildBackend.ReadNativeGuildAsync(client, selection.GuildId, selection.Code, token);

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = DiscordPublicGuildQuerySource.GuildBackend.CreateReadClient();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, client, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Discord public guild read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Discord public guild could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide public Discord invite codes and exact guild IDs.");
        connection.RequireOnly("invites");
        var raw = connection.Require("invites");
        if (raw.Length > 1024)
            throw new NativeConnectionRefusedException("Provide up to three public Discord invite and guild ID pairs.");
        try
        {
            using var document = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 4 });
            var list = document.RootElement;
            if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 1 or > MaxInvites)
                throw new NativeConnectionRefusedException("Supply a JSON array of one to three public invites.");
            var invites = list.EnumerateArray().Select(ReadInvite).OrderBy(invite => invite.GuildId, StringComparer.Ordinal).ToArray();
            if (invites.Select(invite => invite.GuildId).Distinct(StringComparer.Ordinal).Count() != invites.Length ||
                invites.Select(invite => invite.Code).Distinct(StringComparer.Ordinal).Count() != invites.Length)
                throw new NativeConnectionRefusedException("Choose distinct Discord guild IDs and invite codes.");
            var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(invites)));
            return new Settings(invites, scope);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException ||
            error is InvalidOperationException and not NativeConnectionRefusedException)
        {
            throw new NativeConnectionRefusedException("Each Discord invite needs a string code and guild ID.");
        }
    }

    private static GuildInvite ReadInvite(JsonElement row)
    {
        if (row.EnumerateObject().Count() != 2)
            throw new NativeConnectionRefusedException("Each Discord invite must contain code and guildId.");
        var code = row.GetProperty("code").GetString();
        var id = row.GetProperty("guildId").GetString();
        if (code is null || code.Length is < 1 or > 32 ||
            code.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_')) ||
            !ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var snowflake) ||
            snowflake == 0 || id != snowflake.ToString(CultureInfo.InvariantCulture))
            throw new NativeConnectionRefusedException("Provide a public invite code and canonical decimal Discord guild ID.");
        return new GuildInvite(code, id);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record GuildInvite(string Code, string GuildId);

    private sealed record Settings(GuildInvite[] Invites, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Invites.Length)
                throw new ArgumentException("The Discord invite cursor does not belong to this attestation selection.");
            return offset;
        }
    }
}
