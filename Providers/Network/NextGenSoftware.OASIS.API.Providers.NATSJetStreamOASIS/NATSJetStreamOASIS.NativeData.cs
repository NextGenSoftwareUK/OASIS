#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NATS.Client.Core;
using NATS.Client.JetStream;
using NATS.Client.JetStream.Models;
using NATS.Net;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS;

public partial class NATSJetStreamOASIS : INativeDataQueryProvider
{
    public ProviderType NativeDataProviderType => Core.Enums.ProviderType.NATSJetStreamOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => ParseNativeEndpoint(connection).AbsoluteUri;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadNativeAsync<IReadOnlyList<NativeDataSource>>(connection, async (jetStream, token) =>
        {
            var sources = new List<NativeDataSource>();
            await foreach (var stream in jetStream.ListStreamsAsync(cancellationToken: token))
            {
                if (IsNativeStream(stream.Info.Config.Name))
                    sources.Add(new NativeDataSource(stream.Info.Config.Name, "stream", checked((long)stream.Info.State.Messages)));
            }
            return sources.OrderBy(source => source.Name, StringComparer.Ordinal).ToArray();
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadNativeAsync(connection, async (jetStream, token) =>
        {
            if (!IsNativeStream(sourceName) || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select an application stream and a page size from 1 to 1000.");

            var stream = await jetStream.GetStreamAsync(sourceName, cancellationToken: token);
            var first = stream.Info.State.FirstSeq;
            var last = stream.Info.State.LastSeq;
            var generation = stream.Info.Created.UtcDateTime.Ticks;
            if (continuationToken != null)
            {
                var parts = continuationToken.Split(':');
                if (parts.Length != 3 ||
                    !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var originalGeneration) ||
                    !ulong.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var next) ||
                    !ulong.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var originalLast) ||
                    originalGeneration != generation || next == 0 || next > originalLast)
                    throw new ArgumentException("The JetStream continuation token is invalid for this stream.");

                first = Math.Max(first, next);
                last = Math.Min(last, originalLast);
            }

            var records = new List<NativeRecord>();
            while (first != 0 && first <= last)
            {
                StreamMsgGetResponse response;
                try
                {
                    response = await jetStream.JSRequestResponseAsync<StreamMsgGetRequest, StreamMsgGetResponse>(
                        "$JS.API.STREAM.MSG.GET." + sourceName,
                        new StreamMsgGetRequest { Seq = first, NextBySubj = ">" }, token);
                }
                catch (NatsJSApiException cause) when (cause.Error.ErrCode == 10037)
                {
                    break;
                }

                var message = response.Message ?? throw new InvalidOperationException("JetStream did not return a stored message.");
                if (message.Seq < first)
                    throw new InvalidOperationException("JetStream returned a sequence before the requested position.");
                if (message.Seq > last)
                    break;
                if (records.Count == pageSize)
                    return new NativeRecordPage(records, FormattableString.Invariant($"{generation}:{message.Seq}:{last}"));

                var sequence = message.Seq.ToString(CultureInfo.InvariantCulture);
                records.Add(new NativeRecord(sourceName, FormattableString.Invariant($"{generation}:{sequence}"),
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["sequence"] = sequence,
                        ["subject"] = message.Subject,
                        ["publishedUtc"] = message.Time.UtcDateTime,
                        ["payloadBase64"] = Convert.ToBase64String(message.Data.Span)
                    }));
                if (message.Seq == last)
                    break;
                first = message.Seq + 1;
            }
            return new NativeRecordPage(records, null);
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

    private static async Task<OASISResult<T>> ReadNativeAsync<T>(NativeConnection? connection,
        Func<INatsJSContext, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var endpoint = ParseNativeEndpoint(connection);
            var pinned = (await NativeConnectionGuard.ResolvePublicAsync(endpoint.IdnHost, cancellationToken))[0];
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            await using var client = new NatsConnection(NatsOpts.Default with
            {
                Url = endpoint.AbsoluteUri,
                ConnectTimeout = NativeImportOptions.ConnectTimeout,
                RequestTimeout = NativeImportOptions.ReadTimeout,
                MaxReconnectRetry = 0,
                MaxPayloadHardCap = 4 * 1024 * 1024,
                AuthOpts = new NatsAuthOpts
                {
                    Username = connection!.Optional("username"),
                    Password = connection.Optional("password"),
                    Token = connection.Optional("token")
                },
                TlsOpts = NatsTlsOpts.Default with
                {
                    Mode = endpoint.Scheme == "tls" ? TlsMode.Require : TlsMode.Disable,
                    ConfigureClientAuthentication = options =>
                    {
                        options.TargetHost = endpoint.IdnHost;
                        return ValueTask.CompletedTask;
                    }
                }
            })
            {
                OnConnectingAsync = target =>
                {
                    if (!string.Equals(target.Host.Trim('[', ']'), endpoint.IdnHost, StringComparison.OrdinalIgnoreCase) ||
                        target.Port != endpoint.Port)
                        throw new NativeConnectionRefusedException("JetStream may only connect to the supplied endpoint.");

                    return ValueTask.FromResult((pinned.ToString(), endpoint.Port));
                }
            };

            return new OASISResult<T>(await read(client.CreateJetStreamContext(), deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (ArgumentException cause)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The JetStream read exceeded its configured deadline.");
        }
        catch (Exception cause) when (cause is NatsException or NatsJSException or InvalidOperationException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The JetStream source could not be read.");
        }
    }

    private static Uri ParseNativeEndpoint(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Send a JetStream connection with a NATS TLS endpoint.");
        connection.RequireOnly("url", "username", "password", "token");
        var value = connection.Require("url");
        if (value.Contains(',') || !Uri.TryCreate(value, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != "tls" && !(endpoint.Scheme == "nats" && NativeConnectionGuard.AllowPrivate)) ||
            endpoint.Host.Length == 0 || endpoint.UserInfo.Length > 0 || endpoint.Query.Length > 0 ||
            endpoint.Fragment.Length > 0 || endpoint.AbsolutePath is not ("" or "/"))
            throw new NativeConnectionRefusedException("Use one tls:// NATS endpoint with credentials in separate settings.");

        var hasUser = !string.IsNullOrEmpty(connection.Optional("username"));
        var hasPassword = !string.IsNullOrEmpty(connection.Optional("password"));
        var hasToken = !string.IsNullOrEmpty(connection.Optional("token"));
        if (hasUser != hasPassword || (hasUser && hasToken))
            throw new NativeConnectionRefusedException("Use either a token or both a username and password.");

        return new UriBuilder(endpoint) { Port = endpoint.Port < 0 ? 4222 : endpoint.Port }.Uri;
    }

    private static bool IsNativeStream(string? name) =>
        name is { Length: > 0 and <= 255 } &&
        !name.StartsWith("KV_", StringComparison.OrdinalIgnoreCase) &&
        !name.StartsWith("OBJ_", StringComparison.OrdinalIgnoreCase) &&
        name.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
}
