#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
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

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS;

/// <summary>Reads reviewed public issuer summaries from the Sui mainnet authenticator state.</summary>
public sealed class SuiZkLoginNativeIssuerReader : INativeDataQueryProvider
{
    internal const string Source = "sui-zklogin-issuers/mainnet";
    public ProviderType NativeDataProviderType => ProviderType.SuiZkLoginOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        Capture(connection);
        return SuiZkLoginAuthenticatorReader.Endpoint;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await reader.ReadAsync(settings.Issuers[..1], token);
            return [new NativeDataSource(Source, "public Sui zkLogin issuer summaries")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Sui zkLogin issuer source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Issuers.Length, start + pageSize);
            var observations = await reader.ReadAsync(settings.Issuers[start..end], token);
            var records = observations.Where(row => row.ActiveKeyCount > 0).Select(row =>
                new NativeRecord(Source, row.Issuer, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["name"] = row.Issuer,
                    ["SuiZkLoginIssuer"] = row.Issuer,
                    ["SuiZkLoginActiveKeyCount"] = row.ActiveKeyCount,
                    ["SuiZkLoginMostRecentKeyEpoch"] = row.MostRecentKeyEpoch,
                    ["SuiZkLoginAuthenticatorDigest"] = row.Digest
                })).ToArray();
            var next = end < settings.Issuers.Length ? settings.Scope + ":" + Number(end) : null;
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
        Func<Settings, SuiZkLoginAuthenticatorReader, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var reader = new SuiZkLoginAuthenticatorReader();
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Sui zkLogin issuer read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Sui zkLogin issuer could not be read.");
        }
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide exact reviewed Sui zkLogin issuer URLs.");
        connection.RequireOnly("issuers");
        var raw = connection.Require("issuers");
        if (raw.Length > 100)
            throw new NativeConnectionRefusedException("Provide at most three reviewed Sui zkLogin issuers.");
        var issuers = raw.Split(',', StringSplitOptions.TrimEntries);
        if (issuers.Length is < 1 or > 3 || issuers.Any(item => !SuiZkLoginAuthenticatorReader.Issuers.Contains(item, StringComparer.Ordinal)) ||
            issuers.Distinct(StringComparer.Ordinal).Count() != issuers.Length)
            throw new NativeConnectionRefusedException("Choose distinct reviewed Google, Apple or Facebook issuer URLs.");
        Array.Sort(issuers, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", issuers))));
        return new Settings(issuers, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string[] Issuers, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Issuers.Length)
                throw new ArgumentException("The Sui zkLogin cursor does not belong to this source selection.");
            return offset;
        }
    }
}
