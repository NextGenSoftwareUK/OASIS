#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS;

/// <summary>Reads caller-selected finalized Solana account metadata from QuickNode.</summary>
public sealed class QuickNodeNativeSolanaReader : INativeDataQueryProvider
{
    private const string Source = "quicknode-solana-finalized-accounts";
    private const string Genesis = "5eykt4UsFv8P8NJdTREpY1vzqKqZKvdpKuc147dw2N9d";
    private static readonly Uri Endpoint = new("https://docs-demo.solana-mainnet.quiknode.pro/");
    public ProviderType NativeDataProviderType => ProviderType.QuickNodeOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return Endpoint.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await ReadAccountsAsync(reader, settings.Addresses[..1], token);
            return [new NativeDataSource(Source, "finalized Solana account metadata through QuickNode")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the QuickNode Solana accounts source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Addresses.Length, start + pageSize);
            var records = await ReadAccountsAsync(reader, settings.Addresses[start..end], token);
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

    private static async Task<IReadOnlyList<NativeRecord>> ReadAccountsAsync(HttpClient client, string[] addresses,
        CancellationToken cancellationToken)
    {
        try
        {
            return await SolanaPublicAccountMetadataSource.ReadFinalizedNativeRecordsAsync(
                client, Endpoint, Genesis, Source, addresses, cancellationToken);
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.TooManyRequests or
            HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
        {
            // The public demo can throttle a burst of exact lookups. This side-effect-free read has one bounded retry.
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            return await SolanaPublicAccountMetadataSource.ReadFinalizedNativeRecordsAsync(
                client, Endpoint, Genesis, Source, addresses, cancellationToken);
        }
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var reader = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                MaxResponseContentBufferSize = 256 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The QuickNode Solana account read timed out.");
        }
        catch (HttpRequestException error) when (error.StatusCode is { } status)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", $"The QuickNode Solana endpoint returned HTTP {(int)status}.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested QuickNode Solana account selection could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide public Solana mainnet account addresses.");
        connection.RequireOnly("addresses");
        var raw = connection.Require("addresses");
        if (raw.Length > 384)
            throw new NativeConnectionRefusedException("Provide up to eight canonical Solana account addresses.");
        var ids = raw.Split(',', StringSplitOptions.TrimEntries);
        if (ids.Length is < 1 or > 8 || ids.Any(id => !IsAddress(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose one to eight distinct canonical Solana account addresses.");
        var addresses = ids.Order(StringComparer.Ordinal).ToArray();
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", addresses))));
        return new Settings(addresses, scope);
    }

    private static bool IsAddress(string value)
    {
        if (value.Length is < 32 or > 44)
            return false;
        try
        {
            var key = new PublicKey(value);
            return key.KeyBytes.Length == 32 && new PublicKey(key.KeyBytes).Key == value;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or InvalidOperationException)
        {
            return false;
        }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string[] Addresses, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Addresses.Length)
                throw new ArgumentException("The QuickNode Solana accounts cursor does not belong to this source selection.");
            return offset;
        }
    }
}
