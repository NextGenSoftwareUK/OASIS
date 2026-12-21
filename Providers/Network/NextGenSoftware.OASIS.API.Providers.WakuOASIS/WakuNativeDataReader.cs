#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.WakuOASIS;

/// <summary>Reads a bounded list of exact application message hashes through an owned Waku Store node.</summary>
public sealed class WakuNativeDataReader : INativeDataQueryProvider
{
    private const int MaximumHashes = 16;
    private static readonly Regex MessageHash = new(@"\A0x[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.WakuOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Settings.Capture(connection);
        return settings.Endpoint.GetLeftPart(UriPartial.Authority) + settings.PubsubTopic;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await GetMessageAsync(settings, client, settings.Hashes[0], token);
            return [new NativeDataSource(settings.ContentTopic, "exact Waku Store messages")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != settings.ContentTopic || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the configured content topic and a page size from 1 to 1000.");
            var index = 0;
            if (continuationToken != null)
            {
                index = Array.BinarySearch(settings.Hashes, continuationToken, StringComparer.Ordinal) + 1;
                if (index <= 0)
                    throw new ArgumentException("Invalid Waku hash continuation.");
            }

            var records = new List<NativeRecord>();
            while (index < settings.Hashes.Length && records.Count < pageSize)
            {
                var hash = settings.Hashes[index++];
                var stored = await GetMessageAsync(settings, client, hash, token);
                if (stored == null)
                    continue;
                records.Add(new NativeRecord(sourceName, hash, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["messageHash"] = hash,
                    ["pubsubTopic"] = settings.PubsubTopic,
                    ["contentTopic"] = settings.ContentTopic,
                    ["timestampNanoseconds"] = stored.Timestamp,
                    ["payloadBase64"] = Convert.ToBase64String(stored.Payload),
                    ["metadataBase64"] = Convert.ToBase64String(stored.Metadata)
                }));
            }

            return new NativeRecordPage(records, index < settings.Hashes.Length ? settings.Hashes[index - 1] : null);
        }, cancellationToken);

    private static Task<WakuExactStoreMessage?> GetMessageAsync(Settings settings, HttpClient client, string hash,
        CancellationToken cancellationToken) =>
        WakuExactStoreMessage.ReadAsync(client, "store/v3/messages?includeData=true&pageSize=4&hashes=" + hash,
            hash, settings.PubsubTopic, settings.ContentTopic, cancellationToken);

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
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler()) { BaseAddress = settings.Endpoint };
            if (settings.Token != null)
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.Token);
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Waku Store read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or HttpRequestException
            or JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Waku Store message or its application topics could not be verified.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string PubsubTopic, string ContentTopic, string[] Hashes, string? Token)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath != "/" || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide an HTTPS Waku Store REST origin.");

            var pubsub = connection.Require("pubsubTopic");
            var content = connection.Require("contentTopic");
            if (!IsTopic(pubsub) || !IsTopic(content))
                throw new ArgumentException("Provide the application pubsub and content topics.");
            var input = connection.Require("hashes");
            if (input.Length > MaximumHashes * 67)
                throw new ArgumentException("Select up to 16 application message hashes.");
            var hashes = input.Split(',');
            if (hashes.Length > MaximumHashes || hashes.Any(hash => !MessageHash.IsMatch(hash)) ||
                hashes.Distinct(StringComparer.Ordinal).Count() != hashes.Length)
                throw new ArgumentException("Provide distinct lowercase 0x-prefixed Waku hashes separated by commas.");
            Array.Sort(hashes, StringComparer.Ordinal);
            return new Settings(endpoint, pubsub, content, hashes, connection.Optional("apiToken"));
        }

        private static bool IsTopic(string topic) =>
            topic.StartsWith("/", StringComparison.Ordinal) && topic.Length is > 1 and <= 256 &&
            topic.All(character => character >= '!' && character <= '~');
    }
}
