#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

namespace NextGenSoftware.OASIS.API.Providers.AppwriteOASIS;

/// <summary>Reads documents from a caller-owned Appwrite collection using its native document IDs.</summary>
public sealed class AppwriteNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumPageSize = 99;
    private static readonly Regex ResourceId = new(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,35}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.AppwriteOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var target = Settings.Capture(connection);
        return $"{target.Endpoint.AbsoluteUri.TrimEnd('/')}/{target.Project}/{target.Database}";
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, backend, token) =>
        {
            await backend.ReadDocumentPageAsync([new { method = "limit", values = new[] { 1 } }], token);
            return [new NativeDataSource(settings.Collection, "Appwrite document collection")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, backend, token) =>
        {
            if (sourceName != settings.Collection || pageSize is < 1 or > 1000 ||
                (continuationToken != null && !ResourceId.IsMatch(continuationToken)))
                throw new ArgumentException("Select the configured collection and a page size from 1 to 1000 with a valid cursor.");

            var take = Math.Min(pageSize, MaximumPageSize);
            var queries = new List<object>
            {
                new { method = "orderAsc", attribute = "$id" },
                new { method = "limit", values = new[] { take + 1 } }
            };
            if (continuationToken != null)
                queries.Add(new { method = "cursorAfter", values = new[] { continuationToken } });

            var page = await backend.ReadDocumentPageAsync(queries, token);
            if (page.GetArrayLength() > take + 1)
                throw new InvalidDataException("Appwrite returned more documents than requested.");

            var keys = new HashSet<string>(StringComparer.Ordinal);
            var records = new List<NativeRecord>();
            foreach (var doc in page.EnumerateArray())
            {
                var id = doc.GetProperty("$id").GetString();
                if (id == null || id == continuationToken || !ResourceId.IsMatch(id) || !keys.Add(id) ||
                    doc.GetProperty("$collectionId").GetString() != settings.Collection ||
                    doc.GetProperty("$databaseId").GetString() != settings.Database)
                    throw new InvalidDataException("Appwrite returned an unexpected document identity.");

                if (records.Count < take)
                    records.Add(new NativeRecord(sourceName, id, doc.EnumerateObject()
                        .ToDictionary(field => field.Name, field => ToField(field.Value), StringComparer.Ordinal)));
            }

            return new NativeRecordPage(records, keys.Count > take ? records[^1].NativeKey : null);
        }, cancellationToken);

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
        Func<Settings, AppwriteDocumentBackend, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 8 * 1024 * 1024
            };
            var backend = new AppwriteDocumentBackend(settings.Endpoint.AbsoluteUri, settings.Project,
                settings.ApiKey, settings.Database, settings.Collection, client);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, backend, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Appwrite document read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Appwrite collection could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Project, string ApiKey, string Database, string Collection)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                !endpoint.AbsolutePath.TrimEnd('/').EndsWith("/v1", StringComparison.Ordinal) ||
                endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Appwrite API endpoint ending in /v1.");

            var project = connection.Require("projectId");
            var database = connection.Require("databaseId");
            var collection = connection.Require("collectionId");
            if (!ResourceId.IsMatch(project) || !ResourceId.IsMatch(database) || !ResourceId.IsMatch(collection))
                throw new ArgumentException("Provide valid Appwrite project, database and collection IDs.");
            return new Settings(endpoint, project, connection.Require("apiKey"), database, collection);
        }
    }
}
