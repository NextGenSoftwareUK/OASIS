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
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.PrivyOASIS;

/// <summary>Reads public signing-key metadata from the selected Privy app’s JWKS.</summary>
public sealed class PrivyNativeJwksReader : INativeDataQueryProvider
{
    private const string Source = "privy-public-verification-keys";
    private static readonly Uri Origin = new("https://api.privy.io/");

    public ProviderType NativeDataProviderType => ProviderType.PrivyOASIS;

    public string DescribeNativeConnection(NativeConnection? connection) =>
        Origin.AbsoluteUri + "v1/apps/" + Capture(connection) + "/jwks.json";

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (appId, client, token) =>
        {
            await ReadKeysAsync(client, appId, token);
            return [new NativeDataSource(Source, "Public Privy app verification key metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (appId, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Privy verification key source and a page size from 1 to 1000.");
            var records = await ReadKeysAsync(client, appId, token);
            var fingerprint = Encoding.ASCII.GetBytes(string.Join(',', records.Select(record => record.NativeKey)));
            var scope = NativeJsonFile.Scope(appId, fingerprint);
            var start = NativeJsonFile.Offset(continuationToken, scope);
            if (start != 0 && start >= records.Count)
                throw new ArgumentException("The cursor is beyond the end of this key set.");
            var end = Math.Min(start + pageSize, records.Count);
            return new NativeRecordPage(records.GetRange(start, end - start),
                end < records.Count ? FormattableString.Invariant($"{scope}:{end}") : null);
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
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID",
                "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<List<NativeRecord>> ReadKeysAsync(HttpClient client, string appId, CancellationToken token)
    {
        using var response = await client.GetAsync("v1/apps/" + appId + "/jwks.json", token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var keys = document.RootElement.GetProperty("keys");
        if (keys.GetArrayLength() > 64)
            throw new InvalidDataException("Privy returned too many verification keys.");

        var records = new List<NativeRecord>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in keys.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var kid = key.GetProperty("kid").GetString();
            var algorithm = key.GetProperty("alg").GetString();
            var keyType = key.GetProperty("kty").GetString();
            var curve = key.GetProperty("crv").GetString();
            var use = key.GetProperty("use").GetString();
            if (kid is not { Length: > 0 and <= 128 } || !IsBase64Url(kid) || !seen.Add(kid) ||
                algorithm != "ES256" || keyType != "EC" || curve != "P-256" || use != "sig")
                throw new InvalidDataException("Privy returned unexpected public verification key metadata.");

            records.Add(new NativeRecord(Source, kid, new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = kid,
                ["PrivyAppId"] = appId,
                ["PrivyVerificationKeyId"] = kid,
                ["PrivyAlgorithm"] = algorithm,
                ["PrivyKeyType"] = keyType,
                ["PrivyCurve"] = curve,
                ["PrivyKeyUse"] = use
            }));
        }

        records.Sort((first, second) => StringComparer.Ordinal.Compare(first.NativeKey, second.NativeKey));
        return records;
    }

    private static bool IsBase64Url(string value) =>
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<string, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var appId = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = Origin,
                MaxResponseContentBufferSize = 64 * 1024
            };
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(appId, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Privy public key read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Privy public key set could not be read.");
        }
    }

    private static string Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Send the public Privy application ID.");
        connection.RequireOnly("appId");
        var id = connection.Require("appId");
        if (id.Length is < 20 or > 40 || !id.All(char.IsAsciiLetterOrDigit))
            throw new NativeConnectionRefusedException("Send a valid public Privy application ID.");
        return id;
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

}
