#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Azure;
using Azure.Core.Pipeline;
using Azure.Storage;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS
{
    /// <summary>
    /// Native data import from Azure Blob Storage with credentials the caller supplies. Each container is a source and
    /// each blob a record keyed by its name. There is no configured store.
    /// </summary>
    public partial class AzureStorageOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 100;
        private const long MaximumNativeJsonBytes = 1024 * 1024;
        private static readonly string[] NativeConnectionSettings = { "url", "accountName", "accountKey", "sasToken", "containers", "prefix" };
        private static readonly Regex NativeContainer = new Regex("^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.AzureStorageOASIS;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var url = UsesPublicBlobs(connection) ? PublicBlobSelection.Parse(connection).Origin : NativeTarget.Parse(connection).Url;
            return "azureblob://" + url.Authority.ToLowerInvariant() + url.AbsolutePath.TrimEnd('/');
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            if (UsesPublicBlobs(connection))
                return await ListPublicBlobsAsync(connection, cancellationToken).ConfigureAwait(false);

            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var names = new List<string>(target.Containers);
                if (names.Count == 0)
                    await foreach (var container in client.GetBlobContainersAsync(cancellationToken: cancellationToken).ConfigureAwait(false))
                        names.Add(container.Name);
                result.Result = names.Where(target.Allows).OrderBy(name => name, StringComparer.Ordinal)
                    .Select(name => new NativeDataSource(name, "container", null)).ToList();
                result.Message = $"{result.Result.Count} containers.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing containers failed", "NATIVE_IMPORT_LIST_FAILED");
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            if (UsesPublicBlobs(connection))
                return await ReadPublicBlobsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken).ConfigureAwait(false);

            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable container of this connection.");
                var container = (await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false))
                    .GetBlobContainerClient(sourceName);
                var records = new List<NativeRecord>();
                string? next = continuationToken;
                // The service may answer a page with no blobs and more to come; never hand back an empty page with a token.
                do
                {
                    await foreach (var page in container.GetBlobsAsync(prefix: target.Prefix, cancellationToken: cancellationToken)
                        .AsPages(next, Math.Min(pageSize, MaximumNativePage)).ConfigureAwait(false))
                    {
                        foreach (var blob in page.Values)
                            records.Add(await NativeBlobAsync(container, sourceName, blob, cancellationToken).ConfigureAwait(false));
                        next = string.IsNullOrEmpty(page.ContinuationToken) ? null : page.ContinuationToken;
                        break;
                    }
                } while (records.Count == 0 && next != null);
                result.Result = new NativeRecordPage(records, next!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading container '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<NativeRecord> NativeBlobAsync(BlobContainerClient container, string source, BlobItem blob,
            CancellationToken cancellationToken)
        {
            var size = blob.Properties.ContentLength ?? 0;
            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = blob.Name, ["size"] = size, ["contentType"] = blob.Properties.ContentType!,
                ["etag"] = blob.Properties.ETag?.ToString().Trim('"')!,
                ["lastModified"] = blob.Properties.LastModified?.UtcDateTime!
            };
            if (blob.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && size <= MaximumNativeJsonBytes)
            {
                var content = await container.GetBlobClient(blob.Name).DownloadContentAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    using var document = JsonDocument.Parse(content.Value.Content.ToMemory());
                    if (document.RootElement.ValueKind == JsonValueKind.Object)
                        foreach (var property in document.RootElement.EnumerateObject())
                            if (!fields.ContainsKey(property.Name)) fields[property.Name] = NativeValue(property.Value);
                }
                catch (JsonException) { }
            }
            return new NativeRecord(source, blob.Name, fields);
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

        private static async Task<BlobServiceClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            await NativeConnectionGuard.EnsurePublicHostAsync(target.Url.DnsSafeHost, cancellationToken).ConfigureAwait(false);
            // Every connection the client opens resolves the host again through the guard and connects to the checked
            // addresses, so the name cannot answer differently once the check above has passed.
            var options = new BlobClientOptions { Transport = new HttpClientTransport(NativeConnectionGuard.CreateGuardedHttpHandler()) };
            options.Retry.MaxRetries = 1;
            options.Retry.NetworkTimeout = NativeImportOptions.ReadTimeout;
            var sas = connection.Optional("sasToken");
            if (sas != null) return new BlobServiceClient(target.Url, new AzureSasCredential(sas.TrimStart('?')), options);
            return new BlobServiceClient(target.Url,
                new StorageSharedKeyCredential(connection.Require("accountName"), connection.Require("accountKey")), options);
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is RequestFailedException or InvalidOperationException or ArgumentException or IOException or FormatException
                or AggregateException or System.Net.Http.HttpRequestException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var refused = NativeConnectionGuard.IsRefusal(cause);
            // Service errors quote request details; only the status and error code are repeated.
            var message = refused ? NativeConnectionGuard.Explain(cause)
                : cause is RequestFailedException failed ? $"the service answered {failed.Status} {failed.ErrorCode}" : cause.Message;
            message = connection?.Redact(message, "accountKey", "sasToken") ?? message;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(Uri Url, string[] Containers, string? Prefix)
        {
            /// <summary>OASIS's own containers and system containers are never read.</summary>
            public bool Allows(string name) => name != null && NativeContainer.IsMatch(name)
                && !name.StartsWith("oasis-", StringComparison.Ordinal)
                && (Containers.Length == 0 || Containers.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("Azure Blob native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                // An emulator uses http and carries the account in the path; a real account is an https origin.
                if (!Uri.TryCreate(connection.Require("url"), UriKind.Absolute, out var url)
                    || !(url.Scheme == Uri.UriSchemeHttps && url.AbsolutePath == "/" || NativeConnectionGuard.AllowPrivate)
                    || !string.IsNullOrEmpty(url.UserInfo) || url.Query.Length > 0)
                    throw new NativeConnectionRefusedException("url must be the https blob endpoint of the account; send a SAS token as sasToken.");
                return new NativeTarget(url,
                    (connection.Optional("containers") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    connection.Optional("prefix"));
            }
        }
    }
}
