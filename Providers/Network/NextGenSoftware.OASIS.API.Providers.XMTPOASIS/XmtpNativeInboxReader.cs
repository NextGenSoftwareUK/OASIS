#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Net.Client;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.XMTPOASIS.Protocol;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.XMTPOASIS;

/// <summary>Reads exact Ethereum-address inbox associations from a configured XMTP backend.</summary>
public sealed class XmtpNativeInboxReader : INativeDataQueryProvider
{
    internal const string Source = "xmtp-inbox-identities";
    private const uint EthereumIdentifier = 1;
    public ProviderType NativeDataProviderType => ProviderType.XMTPOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        return Capture(connection).Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await ReadInboxesAsync(reader, settings.Addresses[..1], token);
            return [new NativeDataSource(Source, "XMTP inbox associations")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the XMTP inbox identity source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Addresses.Length, start + pageSize);
            var records = await ReadInboxesAsync(reader, settings.Addresses[start..end], token);
            var next = end < settings.Addresses.Length ? settings.Scope + ":" + Number(end) : null;
            return new NativeRecordPage(records, next);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit,
            connection, cancellationToken);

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

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, IdentityService.IdentityServiceClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var channel = GrpcChannel.ForAddress(settings.Endpoint, new GrpcChannelOptions
            {
                HttpHandler = NativeConnectionGuard.CreateGuardedHttpHandler(),
                MaxReceiveMessageSize = 32 * 1024
            });
            var reader = new IdentityService.IdentityServiceClient(channel);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (RpcException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The XMTP inbox identity read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            RpcException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested XMTP inbox identity could not be read.");
        }
    }

    private static async Task<IReadOnlyList<NativeRecord>> ReadInboxesAsync(
        IdentityService.IdentityServiceClient client, IReadOnlyList<string> addresses, CancellationToken token)
    {
        var request = new GetInboxIdsRequest();
        foreach (var address in addresses)
            request.Requests.Add(new GetInboxIdsRequest.Types.Request { Identifier = address, IdentifierKind = EthereumIdentifier });

        var reply = await client.GetInboxIdsAsync(request, cancellationToken: token);
        if (reply.Responses.Count != addresses.Count)
            throw new InvalidDataException("XMTP returned an incomplete identity lookup.");
        var records = new List<NativeRecord>(addresses.Count);
        for (var index = 0; index < addresses.Count; index++)
        {
            var row = reply.Responses[index];
            if (row.Identifier != addresses[index] || row.IdentifierKind != EthereumIdentifier)
                throw new InvalidDataException("XMTP returned an identity outside the requested ordering.");
            if (!row.HasInboxId)
                continue;
            if (row.InboxId.Length != 64 || row.InboxId.Any(character => !char.IsAsciiHexDigitLower(character)))
                throw new InvalidDataException("XMTP returned an invalid inbox identity.");
            records.Add(new NativeRecord(Source, row.Identifier, new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = row.Identifier,
                ["XmtpAddress"] = row.Identifier,
                ["XmtpInboxId"] = row.InboxId
            }));
        }
        return records;
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide a backend URL and exact Ethereum addresses.");
        connection.RequireOnly("backendUrl", "addresses");
        var backend = connection.Require("backendUrl");
        if (!Uri.TryCreate(backend, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttps &&
                !(NativeConnectionGuard.AllowPrivate && endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp)) ||
            endpoint.UserInfo.Length != 0 || endpoint.PathAndQuery != "/" || endpoint.Fragment.Length != 0)
            throw new NativeConnectionRefusedException("Provide a credential-free HTTPS XMTP backend origin.");

        var raw = connection.Require("addresses");
        if (raw.Length > 352)
            throw new NativeConnectionRefusedException("Provide up to eight exact Ethereum addresses.");
        var addresses = raw.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
        if (addresses.Length is < 1 or > 8 || addresses.Any(address =>
                address.Length != 42 || !address.StartsWith("0x", StringComparison.Ordinal) ||
                address.AsSpan(2).ContainsAnyExcept("0123456789abcdef")) ||
            addresses.Distinct(StringComparer.Ordinal).Count() != addresses.Length)
            throw new NativeConnectionRefusedException("Choose distinct exact Ethereum addresses.");
        Array.Sort(addresses, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            endpoint.AbsoluteUri + "|" + string.Join(",", addresses))));
        return new Settings(endpoint, addresses, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string[] Addresses, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Addresses.Length)
                throw new ArgumentException("The XMTP inbox cursor does not belong to this source selection.");
            return offset;
        }
    }
}
