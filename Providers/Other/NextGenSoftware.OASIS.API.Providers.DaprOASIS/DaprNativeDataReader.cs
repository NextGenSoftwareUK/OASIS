#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DaprOASIS;

/// <summary>Reads known application JSON state keys through the owning Dapr sidecar.</summary>
public sealed class DaprNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumKeys = 128;

    public ProviderType NativeDataProviderType => ProviderType.DaprOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Settings.Capture(connection);
        return settings.Endpoint.GetLeftPart(UriPartial.Authority) + "/v1.0/state/" + settings.Store;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await GetStateAsync(client, settings, settings.Keys[0], token);
            return [new NativeDataSource(settings.Store, "explicit Dapr state keys")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != settings.Store || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the configured state store and a page size from 1 to 1000.");
            var records = new List<NativeRecord>();
            var index = 0;
            if (continuationToken != null)
            {
                index = Array.BinarySearch(settings.Keys, continuationToken, StringComparer.Ordinal) + 1;
                if (index <= 0)
                    throw new ArgumentException("Invalid Dapr state continuation key.");
            }
            while (index < settings.Keys.Length && records.Count < Math.Min(pageSize, 32))
            {
                var item = await GetStateAsync(client, settings, settings.Keys[index++], token);
                if (item != null)
                    records.Add(item);
            }

            return new NativeRecordPage(records, index < settings.Keys.Length ? settings.Keys[index - 1] : null);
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

    private static async Task<NativeRecord?> GetStateAsync(HttpClient client, Settings settings, string key,
        CancellationToken cancellationToken)
    {
        var path = "v1.0/state/" + settings.Store + "/" + Uri.EscapeDataString(key);
        using var response = await client.GetAsync(path, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent)
            return null;
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException("Dapr did not return the application state.", null, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
        var value = document.RootElement;
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["key"] = key,
            ["valueJson"] = value.GetRawText()
        };
        if (value.ValueKind == JsonValueKind.Object)
            foreach (var field in value.EnumerateObject())
                fields.TryAdd(field.Name, ToField(field.Value));

        return new NativeRecord(settings.Store, key, fields);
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

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = settings.Endpoint,
                MaxResponseContentBufferSize = 128 * 1024
            };
            if (settings.Token != null)
                client.DefaultRequestHeaders.Add("dapr-api-token", settings.Token);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Dapr application state read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Dapr application state could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Store, string? Token, string[] Keys)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Dapr sidecar origin.");

            var store = connection.Require("storeName");
            if (store.Length is < 1 or > 63 || !char.IsAsciiLetterOrDigit(store[0]) ||
                store.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-'))
                throw new ArgumentException("Provide a valid Dapr state store component name.");
            var keyList = connection.Require("keys");
            if (keyList.Length > MaximumKeys * 513)
                throw new ArgumentException("Provide at most 128 Dapr state keys.");
            var keys = keyList.Split(',');
            if (keys.Length > MaximumKeys || keys.Any(key => key.Length is < 1 or > 512 || key is "." or ".." ||
                key.Contains("||", StringComparison.Ordinal) || key.StartsWith("oasis/", StringComparison.Ordinal) ||
                key.Any(character => character is '/' or '\\' || char.IsControl(character))) ||
                keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new ArgumentException("Provide distinct application state keys separated by commas.");
            Array.Sort(keys, StringComparer.Ordinal);

            return new Settings(endpoint, store, connection.Optional("apiToken"), keys);
        }
    }
}
