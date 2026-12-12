#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.UrbitOASIS;

/// <summary>Reads caller-owned application JSON rows through the Urbit Eyre scry API.</summary>
public sealed class UrbitNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "scry-records";
    private const int MaximumRows = 1000;
    private static readonly Regex ScryPath = new(@"\A/~/scry/[a-z0-9-]+(?:/[A-Za-z0-9_~.-]+)+\.json\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.UrbitOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Settings.Capture(connection).Identity;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            using var rows = await ReadRowsAsync(settings, client, token);
            if (rows.RootElement.GetArrayLength() > 0)
                _ = NativeKey(rows.RootElement[0], settings.KeyColumn);
            return [new NativeDataSource(Source, "Urbit Eyre JSON scry")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000 ||
                continuationToken is { Length: < 1 or > 512 })
                throw new ArgumentException("Select the configured scry source, a valid cursor and a page size from 1 to 1000.");
            using var data = await ReadRowsAsync(settings, client, token);
            if (data.RootElement.GetArrayLength() > MaximumRows)
                throw new InvalidDataException("Select an application scry with at most 1,000 rows.");

            var rows = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var row in data.RootElement.EnumerateArray())
                if (!rows.TryAdd(NativeKey(row, settings.KeyColumn), row))
                    throw new InvalidDataException("The selected Urbit key column contains duplicate values.");
            var subsequent = rows.Where(row => StringComparer.Ordinal.Compare(row.Key, continuationToken) > 0).ToArray();
            var records = subsequent.Take(pageSize).Select(row => new NativeRecord(sourceName, row.Key,
                row.Value.EnumerateObject().ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal)))
                .ToArray();
            return new NativeRecordPage(records, records.Length < subsequent.Length ? records[^1].NativeKey : null);
        }, cancellationToken);

    private static async Task<JsonDocument> ReadRowsAsync(Settings settings, HttpClient client, CancellationToken token)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["password"] = settings.LoginCode });
        using var login = await client.PostAsync("~/login", form, token);
        login.EnsureSuccessStatusCode();
        if (!login.Headers.TryGetValues("Set-Cookie", out var headers))
            throw new InvalidDataException("Eyre did not return a session cookie.");

        var jar = new CookieContainer();
        foreach (var header in headers)
            jar.SetCookies(settings.Endpoint, header);
        var authentication = jar.GetCookies(new Uri(settings.Endpoint, settings.Path)).Cast<Cookie>()
            .Where(cookie => cookie.Name.StartsWith("urbauth-", StringComparison.Ordinal))
            .Select(cookie => cookie.Name + "=" + cookie.Value).ToArray();
        if (authentication.Length != 1)
            throw new InvalidDataException("Eyre did not return exactly one ship authentication cookie.");

        using var request = new HttpRequestMessage(HttpMethod.Get, settings.Path);
        request.Headers.Add("Cookie", authentication[0]);
        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        using var payload = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var root = payload.RootElement;
        return JsonDocument.Parse(root.ValueKind == JsonValueKind.String ? root.GetString()! : root.GetRawText());
    }

    private static string NativeKey(JsonElement row, string column)
    {
        if (!row.TryGetProperty(column, out var key))
            throw new InvalidDataException("The Urbit key column is missing.");
        var value = key.ValueKind switch
        {
            JsonValueKind.String => key.GetString(),
            JsonValueKind.Number when key.TryGetInt64(out var integer) => integer.ToString(CultureInfo.InvariantCulture),
            _ => null
        };
        return value is { Length: >= 1 and <= 512 } ? value :
            throw new InvalidDataException("The Urbit key column must have nonempty string or signed integer values.");
    }

    private static object ToField(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDouble(out var real) && double.IsFinite(real) => real,
        JsonValueKind.Null => null!,
        _ => value.Clone()
    };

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

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            // Only the checked ship cookie is sent: the handler must not also store and resend the login cookies.
            var handler = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
            handler.UseCookies = false;
            using var client = new HttpClient(handler)
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Urbit application table read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Urbit application table or key column could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Path, string KeyColumn, string LoginCode)
    {
        public string Identity => Endpoint.GetLeftPart(UriPartial.Authority) + Path;

        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Urbit Eyre origin.");
            var path = connection.Require("scryPath");
            var key = connection.Require("keyField");
            var code = connection.Require("loginCode");
            if (path.Length > 2048 || !ScryPath.IsMatch(path) || path.Split('/').Any(segment => segment is "." or "..") ||
                key.Length is < 1 or > 128 || key.Any(char.IsControl) ||
                code.Length > 128 || code.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
                throw new ArgumentException("Provide a JSON Eyre scry path, the native key field, and a valid ship login code.");
            return new Settings(endpoint, path, key, code);
        }
    }
}
