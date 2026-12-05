#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.MemcachedOASIS;

/// <summary>Reads an explicit list of application items using the Memcached retrieval protocol.</summary>
public sealed class MemcachedNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "items";
    private const int MaximumKeys = 128;
    private const int MaximumItemBytes = 64 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public ProviderType NativeDataProviderType => ProviderType.MemcachedOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) => Settings.Capture(connection).Endpoint.AbsoluteUri;

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, stream, token) =>
        {
            await GetAsync(stream, settings.Keys[0], token);
            return [new NativeDataSource(Source, "explicit cache items")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, stream, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the items source and a page size from 1 to 1000.");

            var records = new List<NativeRecord>();
            var index = 0;
            if (continuationToken != null)
            {
                index = Array.BinarySearch(settings.Keys, continuationToken, StringComparer.Ordinal) + 1;
                if (index <= 0)
                    throw new ArgumentException("Invalid Memcached continuation key.");
            }
            while (index < settings.Keys.Length && records.Count < pageSize)
            {
                var item = await GetAsync(stream, settings.Keys[index++], token);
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

    private static async Task<NativeRecord?> GetAsync(Stream stream, string key, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"get {key}\r\n"), cancellationToken);
        await stream.FlushAsync(cancellationToken);
        var header = await ReadLineAsync(stream, cancellationToken);
        if (header == "END")
            return null;

        var parts = header.Split(' ');
        if (parts.Length != 4 || parts[0] != "VALUE" || parts[1] != key ||
            !uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var flags) ||
            !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) ||
            bytes > MaximumItemBytes)
            throw new InvalidDataException("The cache returned an invalid or oversized application item.");

        var payload = new byte[bytes];
        await stream.ReadExactlyAsync(payload.AsMemory(), cancellationToken);
        if (await ReadLineAsync(stream, cancellationToken) != "" ||
            await ReadLineAsync(stream, cancellationToken) != "END")
            throw new InvalidDataException("The cache returned an invalid retrieval frame.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["key"] = key,
            ["flags"] = (long)flags,
            ["valueBase64"] = Convert.ToBase64String(payload)
        };
        try { fields["text"] = StrictUtf8.GetString(payload); }
        catch (DecoderFallbackException) { }

        return new NativeRecord(Source, key, fields);
    }

    private static async Task<string> ReadLineAsync(Stream stream, CancellationToken cancellationToken)
    {
        var line = new byte[300];
        for (var i = 0; i < line.Length; i++)
        {
            await stream.ReadExactlyAsync(line.AsMemory(i, 1), cancellationToken);
            if (i > 0 && line[i] == '\n' && line[i - 1] == '\r')
                return Encoding.ASCII.GetString(line, 0, i - 1);
        }
        throw new InvalidDataException("The cache returned an oversized protocol header.");
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, Stream, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ConnectTimeout);
            var host = settings.Endpoint.IdnHost;
            var tls = settings.Endpoint.Scheme == "memcacheds";
            IPAddress address;
            if (!tls && NativeConnectionGuard.AllowPrivate && IPAddress.TryParse(host, out var literal) && IPAddress.IsLoopback(literal))
                address = literal;
            else if (tls)
                address = (await NativeConnectionGuard.ResolvePublicAsync(host, deadline.Token)).First();
            else
                throw new NativeConnectionRefusedException("A public Memcached connection requires TLS.");

            using var tcp = new TcpClient(address.AddressFamily);
            await tcp.ConnectAsync(address, settings.Endpoint.Port, deadline.Token);
            using var secured = tls ? new SslStream(tcp.GetStream(), leaveInnerStreamOpen: true) : null;
            if (secured != null)
                await secured.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, deadline.Token);

            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            using var stream = new BufferedStream(secured ?? (Stream)tcp.GetStream());
            return new OASISResult<T>(await read(settings, stream, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Memcached read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or IOException
            or AuthenticationException or SocketException or FormatException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Memcached application keys could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string[] Keys)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            var input = connection.Require("endpoint");
            if (!Uri.TryCreate(input, UriKind.Absolute, out var endpoint) ||
                endpoint.Scheme is not ("memcacheds" or "memcached") || endpoint.Port is < 1 or > 65535 ||
                string.IsNullOrEmpty(endpoint.Host) || !string.IsNullOrEmpty(endpoint.UserInfo) ||
                endpoint.AbsolutePath is not ("" or "/") || !string.IsNullOrEmpty(endpoint.Query) ||
                !string.IsNullOrEmpty(endpoint.Fragment))
                throw new ArgumentException("Provide a Memcached endpoint with an explicit port.");

            var keyList = connection.Require("keys");
            if (keyList.Length > MaximumKeys * 251)
                throw new ArgumentException("Provide up to 128 application keys of at most 250 bytes.");
            var keys = keyList.Split(',');
            if (keys.Length > MaximumKeys || keys.Any(key => key.Length is < 1 or > 250 ||
                key.Any(character => character < '!' || character > '~')) ||
                keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new ArgumentException("Provide up to 128 distinct printable ASCII application keys separated by commas.");

            Array.Sort(keys, StringComparer.Ordinal);
            return new Settings(endpoint, keys);
        }
    }
}
