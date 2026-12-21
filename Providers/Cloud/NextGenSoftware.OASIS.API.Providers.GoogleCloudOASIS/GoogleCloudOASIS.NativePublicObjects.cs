#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS;

public partial class GoogleCloudOASIS
{
    private static readonly Uri PublicStorageOrigin = new("https://storage.googleapis.com/");

    private static bool UsesPublicObjects(NativeConnection? connection) =>
        connection?.ContainsKey("publicObjectNames") == true || connection?.ContainsKey("publicBucket") == true;

    private static async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListPublicObjectsAsync(
        NativeConnection connection, CancellationToken token)
    {
        var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
        try
        {
            var target = PublicObjectSelection.Parse(connection);
            using var client = OpenPublicStorage();
            await ReadPublicObjectAsync(client, target.Bucket, target.Names[0], token).ConfigureAwait(false);
            result.Result = [new NativeDataSource(target.Bucket, "Public Cloud Storage object metadata", target.Names.Length)];
            result.IsLoaded = true;
        }
        catch (Exception cause) when (IsNativeFailure(cause, token))
        {
            NativeFailure(result, connection, cause, "Listing the selected public Cloud Storage source failed", "NATIVE_IMPORT_LIST_FAILED");
        }
        return result;
    }

    private static async Task<OASISResult<NativeRecordPage>> ReadPublicObjectsAsync(
        string sourceName, string? continuation, int pageSize, NativeConnection connection, CancellationToken token)
    {
        var result = new OASISResult<NativeRecordPage>();
        try
        {
            var target = PublicObjectSelection.Parse(connection);
            if (sourceName != target.Bucket || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the public Cloud Storage bucket and a page size from 1 to 1000.");
            var offset = NativeJsonFile.Offset(continuation, target.Scope);
            if (offset >= target.Names.Length)
                throw new ArgumentException("The cursor is beyond the selected public objects.");

            using var client = OpenPublicStorage();
            var end = Math.Min(offset + pageSize, target.Names.Length);
            var records = new List<NativeRecord>(end - offset);
            foreach (var name in target.Names[offset..end])
                records.Add(await ReadPublicObjectAsync(client, target.Bucket, name, token).ConfigureAwait(false));

            var next = end < target.Names.Length ? FormattableString.Invariant($"{target.Scope}:{end}") : null;
            result.Result = new NativeRecordPage(records, next!);
            result.IsLoaded = true;
        }
        catch (Exception cause) when (IsNativeFailure(cause, token))
        {
            NativeFailure(result, connection, cause, "Reading the selected public Cloud Storage objects failed", "NATIVE_IMPORT_READ_FAILED");
        }
        return result;
    }

    private static HttpClient OpenPublicStorage() => new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        BaseAddress = PublicStorageOrigin,
        Timeout = NativeImportOptions.ReadTimeout,
        MaxResponseContentBufferSize = 64 * 1024
    };

    private static async Task<NativeRecord> ReadPublicObjectAsync(HttpClient client, string bucket,
        string name, CancellationToken token)
    {
        var path = "storage/v1/b/" + Uri.EscapeDataString(bucket) + "/o/" + Uri.EscapeDataString(name) +
            "?fields=bucket,name,size,contentType,etag,updated,generation";
        using var document = await GetNativeJsonAsync(client, path, token).ConfigureAwait(false);
        var metadata = document.RootElement;
        if (metadata.GetProperty("bucket").GetString() != bucket || metadata.GetProperty("name").GetString() != name ||
            !long.TryParse(metadata.GetProperty("size").GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var size))
            throw new InvalidDataException("Cloud Storage returned unexpected metadata for the requested public object.");
        var updated = metadata.GetProperty("updated");
        if (!updated.TryGetDateTimeOffset(out var timestamp))
            throw new InvalidDataException("Cloud Storage returned an invalid object update timestamp.");
        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = name,
            ["size"] = size,
            ["updated"] = updated.GetString()!,
            ["updatedUtc"] = timestamp.UtcDateTime,
            ["generation"] = metadata.GetProperty("generation").GetString()!
        };
        if (metadata.TryGetProperty("contentType", out var contentType) && contentType.GetString() is { } mediaType)
            fields["contentType"] = mediaType;
        if (metadata.TryGetProperty("etag", out var etag) && etag.GetString() is { } tag)
            fields["etag"] = tag;
        return new NativeRecord(bucket, name, fields);
    }

    private sealed record PublicObjectSelection(string Bucket, string[] Names, string Scope)
    {
        internal static PublicObjectSelection Parse(NativeConnection connection)
        {
            connection.RequireOnly("publicBucket", "publicObjectNames");
            var bucket = connection.Require("publicBucket");
            if (bucket.Length is < 3 or > 222 || bucket.StartsWith("oasis", StringComparison.Ordinal) ||
                !char.IsAsciiLetterOrDigit(bucket[0]) || !char.IsAsciiLetterOrDigit(bucket[^1]) ||
                bucket.Split('.').Any(segment => segment.Length is 0 or > 63) ||
                !bucket.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_' or '.'))
                throw new NativeConnectionRefusedException("Provide a public application bucket name.");

            var json = connection.Require("publicObjectNames");
            if (json.Length > 16 * 1024)
                throw new NativeConnectionRefusedException("Provide one to eight exact public object names as a JSON array.");
            string[]? names;
            try
            {
                names = JsonSerializer.Deserialize<string[]>(json);
            }
            catch (JsonException)
            {
                throw new NativeConnectionRefusedException("Provide one to eight exact public object names as a JSON array.");
            }
            if (names is not { Length: >= 1 and <= 8 } || names.Any(name =>
                string.IsNullOrEmpty(name) || name is "." or ".." || name.Any(char.IsControl) ||
                Encoding.UTF8.GetByteCount(name) > 1024) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                throw new NativeConnectionRefusedException("Provide one to eight distinct, valid Cloud Storage object names.");
            Array.Sort(names, StringComparer.Ordinal);
            var scope = NativeJsonFile.Scope(PublicStorageOrigin.AbsoluteUri + bucket, JsonSerializer.SerializeToUtf8Bytes(names));
            return new PublicObjectSelection(bucket, names, scope);
        }
    }
}
