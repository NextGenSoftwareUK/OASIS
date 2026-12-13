#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.Providers.Shared.S3;

public abstract partial class S3StorageProviderBase
{
    protected virtual bool SupportsPublicAwsNativeObjects => false;

    private bool UsesPublicAwsObjects(NativeConnection? connection) => SupportsPublicAwsNativeObjects &&
        (connection?.ContainsKey("publicBucket") == true || connection?.ContainsKey("publicObjectKeys") == true ||
            connection?.ContainsKey("publicRegion") == true);

    private static async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListPublicAwsObjectsAsync(
        NativeConnection connection, CancellationToken token)
    {
        var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
        try
        {
            var target = PublicAwsSelection.Parse(connection);
            using var client = OpenPublicAwsClient(target.Origin);
            await ReadPublicAwsObjectAsync(client, target.Bucket, target.Keys[0], token).ConfigureAwait(false);
            result.Result = [new NativeDataSource(target.Bucket, "Public AWS S3 object metadata", target.Keys.Length)];
            result.IsLoaded = true;
        }
        catch (Exception cause) when (IsNativeFailure(cause, token))
        {
            NativeFailure(result, connection, cause, "Listing the selected public AWS S3 source failed", "NATIVE_IMPORT_LIST_FAILED");
        }
        return result;
    }

    private static async Task<OASISResult<NativeRecordPage>> ReadPublicAwsObjectsAsync(
        string sourceName, string? continuation, int pageSize, NativeConnection connection, CancellationToken token)
    {
        var result = new OASISResult<NativeRecordPage>();
        try
        {
            var target = PublicAwsSelection.Parse(connection);
            if (sourceName != target.Bucket || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the public AWS S3 bucket and a page size from 1 to 1000.");

            var offset = NativeJsonFile.Offset(continuation, target.Scope);
            if (offset >= target.Keys.Length)
                throw new ArgumentException("The cursor is beyond the selected public AWS S3 objects.");

            using var client = OpenPublicAwsClient(target.Origin);
            var end = Math.Min(offset + pageSize, target.Keys.Length);
            var rows = new List<NativeRecord>(end - offset);
            foreach (var key in target.Keys[offset..end])
                rows.Add(await ReadPublicAwsObjectAsync(client, target.Bucket, key, token).ConfigureAwait(false));

            var next = end < target.Keys.Length ? FormattableString.Invariant($"{target.Scope}:{end}") : null;
            result.Result = new NativeRecordPage(rows, next!);
            result.IsLoaded = true;
        }
        catch (Exception cause) when (IsNativeFailure(cause, token))
        {
            NativeFailure(result, connection, cause, "Reading the selected public AWS S3 objects failed", "NATIVE_IMPORT_READ_FAILED");
        }
        return result;
    }

    private static HttpClient OpenPublicAwsClient(Uri origin) => new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        BaseAddress = origin,
        Timeout = NativeImportOptions.ReadTimeout
    };

    private static async Task<NativeRecord> ReadPublicAwsObjectAsync(HttpClient client, string bucket,
        string key, CancellationToken token)
    {
        var path = bucket + "/" + string.Join('/', key.Split('/').Select(Uri.EscapeDataString));
        using var request = new HttpRequestMessage(HttpMethod.Head, path);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is not long size || size < 0 ||
            response.Content.Headers.LastModified is not DateTimeOffset modified)
            throw new InvalidDataException("AWS S3 returned incomplete public object metadata.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["key"] = key,
            ["size"] = size,
            ["lastModified"] = modified.UtcDateTime
        };
        if (response.Headers.ETag is { } etag)
            fields["etag"] = etag.Tag.Trim('"');
        if (response.Content.Headers.ContentType is { } contentType)
            fields["contentType"] = contentType.ToString();
        return new NativeRecord(bucket, key, fields);
    }

    private sealed record PublicAwsSelection(Uri Origin, string Bucket, string[] Keys, string Scope)
    {
        private static readonly Regex RegionPattern = new(@"^[a-z]{2}(?:-[a-z]{2,12}){1,2}-[1-9][0-9]?$",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        internal static PublicAwsSelection Parse(NativeConnection connection)
        {
            connection.RequireOnly("publicBucket", "publicRegion", "publicObjectKeys");
            var bucket = connection.Require("publicBucket");
            if (!NativeBucket.IsMatch(bucket) || bucket.Contains("..", StringComparison.Ordinal) ||
                bucket == "oasis" || bucket.StartsWith("oasis-", StringComparison.Ordinal))
                throw new NativeConnectionRefusedException("Provide a public AWS S3 application bucket name.");

            var region = connection.Require("publicRegion");
            if (region.Length > 32 || !RegionPattern.IsMatch(region) || region.StartsWith("cn-", StringComparison.Ordinal) ||
                region.StartsWith("us-gov-", StringComparison.Ordinal) || region.StartsWith("us-iso", StringComparison.Ordinal))
                throw new NativeConnectionRefusedException("Provide the bucket’s commercial AWS Region.");

            var json = connection.Require("publicObjectKeys");
            if (json.Length > 16 * 1024)
                throw new NativeConnectionRefusedException("Provide one to eight exact public AWS S3 keys as a JSON array.");

            string[]? keys;
            try
            {
                keys = JsonSerializer.Deserialize<string[]>(json);
            }
            catch (JsonException)
            {
                throw new NativeConnectionRefusedException("Provide one to eight exact public AWS S3 keys as a JSON array.");
            }
            if (keys is not { Length: >= 1 and <= 8 } || keys.Any(key => string.IsNullOrEmpty(key) ||
                key.Any(char.IsControl) || Encoding.UTF8.GetByteCount(key) > 1024 ||
                key.Split('/').Any(segment => segment is "." or "..")) ||
                keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new NativeConnectionRefusedException("Provide one to eight distinct, valid public AWS S3 object keys.");

            Array.Sort(keys, StringComparer.Ordinal);
            var origin = new Uri($"https://s3.{region}.amazonaws.com/");
            var scope = NativeJsonFile.Scope(origin.AbsoluteUri + bucket, JsonSerializer.SerializeToUtf8Bytes(keys));
            return new PublicAwsSelection(origin, bucket, keys, scope);
        }
    }
}
