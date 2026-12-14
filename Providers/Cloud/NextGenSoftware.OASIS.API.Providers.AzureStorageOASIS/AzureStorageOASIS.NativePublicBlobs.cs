#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS;

public partial class AzureStorageOASIS
{
    private static bool UsesPublicBlobs(NativeConnection? connection) => connection?.ContainsKey("publicAccount") == true ||
        connection?.ContainsKey("publicContainer") == true || connection?.ContainsKey("publicBlobNames") == true;

    private static async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListPublicBlobsAsync(
        NativeConnection connection, CancellationToken token)
    {
        var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
        try
        {
            var target = PublicBlobSelection.Parse(connection);
            using var client = OpenPublicBlobClient(target.Origin);
            await ReadPublicBlobAsync(client, target.Container, target.Names[0], token).ConfigureAwait(false);
            result.Result = [new NativeDataSource(target.Container, "Public Azure blob metadata", target.Names.Length)];
            result.IsLoaded = true;
        }
        catch (Exception cause) when (IsNativeFailure(cause, token))
        {
            NativeFailure(result, connection, cause, "Listing the selected public Azure blob source failed", "NATIVE_IMPORT_LIST_FAILED");
        }
        return result;
    }

    private static async Task<OASISResult<NativeRecordPage>> ReadPublicBlobsAsync(
        string sourceName, string? continuation, int pageSize, NativeConnection connection, CancellationToken token)
    {
        var result = new OASISResult<NativeRecordPage>();
        try
        {
            var target = PublicBlobSelection.Parse(connection);
            if (sourceName != target.Container || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the public Azure container and a page size from 1 to 1000.");

            var offset = NativeJsonFile.Offset(continuation, target.Scope);
            if (offset >= target.Names.Length)
                throw new ArgumentException("The cursor is beyond the selected public Azure blobs.");

            using var client = OpenPublicBlobClient(target.Origin);
            var end = Math.Min(offset + pageSize, target.Names.Length);
            var rows = new List<NativeRecord>(end - offset);
            foreach (var key in target.Names[offset..end])
                rows.Add(await ReadPublicBlobAsync(client, target.Container, key, token).ConfigureAwait(false));

            var next = end < target.Names.Length ? FormattableString.Invariant($"{target.Scope}:{end}") : null;
            result.Result = new NativeRecordPage(rows, next!);
            result.IsLoaded = true;
        }
        catch (Exception cause) when (IsNativeFailure(cause, token))
        {
            NativeFailure(result, connection, cause, "Reading the selected public Azure blobs failed", "NATIVE_IMPORT_READ_FAILED");
        }
        return result;
    }

    private static HttpClient OpenPublicBlobClient(Uri origin) => new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        BaseAddress = origin,
        Timeout = NativeImportOptions.ReadTimeout
    };

    private static async Task<NativeRecord> ReadPublicBlobAsync(HttpClient client, string container,
        string name, CancellationToken token)
    {
        var path = string.Join('/', name.Split('/').Select(Uri.EscapeDataString));
        var uri = new Uri(client.BaseAddress!.AbsoluteUri + path, UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Head, uri);
        request.Headers.Add("x-ms-version", "2023-11-03");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is not long size || size < 0 ||
            response.Content.Headers.LastModified is not DateTimeOffset modified)
            throw new InvalidDataException("The public Azure blob response did not include a valid size and modification time.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = name,
            ["size"] = size,
            ["lastModified"] = modified.UtcDateTime
        };
        if (response.Headers.TryGetValues("ETag", out var tags) && tags.FirstOrDefault() is { } etag)
            fields["etag"] = etag.Trim('"');
        if (response.Content.Headers.ContentType is { } contentType)
            fields["contentType"] = contentType.ToString();
        return new NativeRecord(container, name, fields);
    }

    private sealed record PublicBlobSelection(Uri Origin, string Container, string[] Names, string Scope)
    {
        internal static PublicBlobSelection Parse(NativeConnection connection)
        {
            connection.RequireOnly("publicAccount", "publicContainer", "publicBlobNames");
            var account = connection.Require("publicAccount");
            if (account.Length is < 3 or > 24 || !account.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9'))
                throw new NativeConnectionRefusedException("Provide a public Azure storage account name.");

            var container = connection.Require("publicContainer");
            if (!NativeContainer.IsMatch(container) || container.Contains("--", StringComparison.Ordinal) ||
                container == "oasis" || container.StartsWith("oasis-", StringComparison.Ordinal))
                throw new NativeConnectionRefusedException("Provide a public Azure application container name.");

            var json = connection.Require("publicBlobNames");
            if (json.Length > 16 * 1024)
                throw new NativeConnectionRefusedException("Provide one to eight exact Azure blob names as a JSON array.");
            string[]? names;
            try
            {
                names = JsonSerializer.Deserialize<string[]>(json);
            }
            catch (JsonException)
            {
                throw new NativeConnectionRefusedException("Provide one to eight exact Azure blob names as a JSON array.");
            }
            if (names is not { Length: >= 1 and <= 8 } || names.Any(name => string.IsNullOrEmpty(name) ||
                name.Any(char.IsControl) || Encoding.UTF8.GetByteCount(name) > 1024 ||
                name.Split('/').Any(segment => segment is "." or "..")) ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                throw new NativeConnectionRefusedException("Provide one to eight distinct, valid public Azure blob names.");

            Array.Sort(names, StringComparer.Ordinal);
            var origin = new Uri($"https://{account}.blob.core.windows.net/{container}/");
            var scope = NativeJsonFile.Scope(origin.AbsoluteUri, JsonSerializer.SerializeToUtf8Bytes(names));
            return new PublicBlobSelection(origin, container, names, scope);
        }
    }
}
