#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.Providers.Shared.S3
{
    /// <summary>
    /// Native data import from any S3-compatible store with credentials the caller supplies (never the server's own).
    /// Each bucket is a source and each object a record keyed by its object key. There is no configured store.
    /// </summary>
    public abstract partial class S3StorageProviderBase : INativeDataImportProvider
    {
        private const int MaximumNativePage = 100;
        private const long MaximumNativeJsonBytes = 1024 * 1024;
        private static readonly string[] NativeConnectionSettings =
            { "endpoint", "region", "accessKeyId", "secretAccessKey", "sessionToken", "buckets", "prefix" };
        private static readonly Regex NativeBucket = new Regex("^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$", RegexOptions.CultureInvariant);

        public NextGenSoftware.OASIS.API.Core.Enums.ProviderType NativeDataProviderType => ProviderType.Value;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null)
                return null!;
            if (UsesPublicS3Objects(connection))
                return "s3://" + PublicS3Selection.Parse(connection, NativeDataProviderType).Origin.Host;
            return "s3://" + NativeTarget.Parse(connection).Endpoint.Authority.ToLowerInvariant();
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            if (UsesPublicS3Objects(connection))
                return await ListPublicS3ObjectsAsync(connection, cancellationToken).ConfigureAwait(false);

            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                IEnumerable<string> names = target.Buckets;
                if (target.Buckets.Length == 0)
                    names = ((await client.ListBucketsAsync(cancellationToken).ConfigureAwait(false)).Buckets ?? new List<S3Bucket>())
                        .Select(bucket => bucket.BucketName).ToList();
                result.Result = names.Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "bucket", null)).ToList();
                result.Message = $"{result.Result.Count} buckets.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing buckets failed", "NATIVE_IMPORT_LIST_FAILED");
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            if (UsesPublicS3Objects(connection))
                return await ReadPublicS3ObjectsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken).ConfigureAwait(false);

            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable bucket of this connection.");
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                // S3 lists keys in byte order, so the last key returned is where the next page starts.
                var listed = await client.ListObjectsV2Async(new ListObjectsV2Request
                {
                    BucketName = sourceName, Prefix = target.Prefix, StartAfter = continuationToken,
                    MaxKeys = Math.Min(pageSize, MaximumNativePage)
                }, cancellationToken).ConfigureAwait(false);
                var records = new List<NativeRecord>();
                foreach (var item in listed.S3Objects ?? new List<S3Object>())
                {
                    if (item.Size == S3ObjectBackend.TombstoneLength && await IsDeletedAsync(client, sourceName, item.Key, cancellationToken).ConfigureAwait(false))
                        continue;
                    var fields = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["key"] = item.Key, ["size"] = (long)item.Size, ["etag"] = item.ETag?.Trim('"')!,
                        ["lastModified"] = ((DateTime?)item.LastModified)?.ToUniversalTime()!
                    };
                    if (item.Key.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && item.Size <= MaximumNativeJsonBytes)
                        await AddJsonFieldsAsync(client, sourceName, item.Key, fields, cancellationToken).ConfigureAwait(false);
                    records.Add(new NativeRecord(sourceName, item.Key, fields));
                }
                // Continue from the last key S3 returned, which may be a skipped tombstone.
                var more = listed.IsTruncated == true && listed.S3Objects is { Count: > 0 };
                result.Result = new NativeRecordPage(records, more ? listed.S3Objects![^1].Key : null!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading bucket '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<bool> IsDeletedAsync(AmazonS3Client client, string bucket, string key, CancellationToken cancellationToken)
        {
            using var found = await client.GetObjectAsync(bucket, key, cancellationToken).ConfigureAwait(false);
            using var reader = new System.IO.StreamReader(found.ResponseStream);
            return S3ObjectBackend.IsTombstone(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false));
        }

        /// <summary>Adds the top-level properties of a JSON object; anything else keeps only the object's metadata.</summary>
        private static async Task AddJsonFieldsAsync(AmazonS3Client client, string bucket, string key, Dictionary<string, object> fields,
            CancellationToken cancellationToken)
        {
            using var found = await client.GetObjectAsync(bucket, key, cancellationToken).ConfigureAwait(false);
            JsonDocument document;
            try { document = await JsonDocument.ParseAsync(found.ResponseStream, default, cancellationToken).ConfigureAwait(false); }
            catch (JsonException) { return; }
            using (document)
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object) return;
                foreach (var property in document.RootElement.EnumerateObject())
                    if (!fields.ContainsKey(property.Name)) fields[property.Name] = NativeValue(property.Value);
            }
        }

        private static object NativeValue(JsonElement value) => (value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number when value.TryGetDecimal(out var exact) => exact,
            _ => (object)value.GetRawText()
        })!;

        private static async Task<AmazonS3Client> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            var id = connection.Require("accessKeyId");
            var secret = connection.Require("secretAccessKey");
            var session = connection.Optional("sessionToken");
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Endpoint.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            AWSCredentials credentials = session == null ? new BasicAWSCredentials(id, secret) : new SessionAWSCredentials(id, secret, session);
            return new AmazonS3Client(credentials, new AmazonS3Config
            {
                ServiceURL = target.Endpoint.ToString(), AuthenticationRegion = target.Region, ForcePathStyle = true,
                AllowAutoRedirect = false, MaxErrorRetry = 1, Timeout = NativeImportOptions.ReadTimeout,
                // Connections resolve the endpoint through the guard and go to the checked addresses only.
                HttpClientFactory = new GuardedAwsHttpClientFactory()
            });
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is AmazonServiceException or AmazonClientException or InvalidOperationException or ArgumentException or IOException
                or System.Net.Http.HttpRequestException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var refused = NativeConnectionGuard.IsRefusal(cause);
            var text = refused ? NativeConnectionGuard.Explain(cause) : cause.Message;
            var message = connection?.Redact(text, "secretAccessKey", "sessionToken") ?? text;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Endpoint, string Region, string[] Buckets, string? Prefix)
        {
            /// <summary>OASIS's default bucket is never read.</summary>
            public bool Allows(string name) => name != null && NativeBucket.IsMatch(name)
                && !name.Equals("oasis", StringComparison.Ordinal) && !name.StartsWith("oasis-", StringComparison.Ordinal)
                && (Buckets.Length == 0 || Buckets.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("S3 native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint)
                    || !(endpoint.Scheme == Uri.UriSchemeHttps || endpoint.Scheme == Uri.UriSchemeHttp && NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(endpoint.UserInfo) || endpoint.AbsolutePath != "/" || endpoint.Query.Length > 0)
                    throw new NativeConnectionRefusedException("endpoint must be the https origin of an S3-compatible store.");
                return new NativeTarget(endpoint, connection.Optional("region") ?? "us-east-1",
                    (connection.Optional("buckets") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    connection.Optional("prefix"));
            }
        }
    }
}
