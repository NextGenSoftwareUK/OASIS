#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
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

namespace NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS;

/// <summary>Reads explicitly selected wallets owned by the authorized Privy app.</summary>
public sealed class PrivyNativeWalletMetadataReader : INativeDataQueryProvider
{
    private const string Source = "privy-app-wallet-metadata";
    private static readonly Uri Origin = new("https://api.privy.io/");

    public ProviderType NativeDataProviderType => ProviderType.PrivyServerWalletsOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Capture(connection);
        return Origin.AbsoluteUri + "apps/" + settings.AppId + "/wallets";
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, client, token) =>
        {
            await ReadWalletAsync(client, settings.WalletIds[0], token);
            return [new NativeDataSource(Source, "Privy owned-wallet metadata")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, client, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the Privy owned-wallet source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.WalletIds.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var hash in settings.WalletIds[start..end])
                records.Add(await ReadWalletAsync(client, hash, token));

            var next = end < settings.WalletIds.Length ? FormattableString.Invariant($"{settings.Scope}:{end}") : null;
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
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID",
                "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<NativeRecord> ReadWalletAsync(HttpClient client, string id, CancellationToken token)
    {
        using var response = await client.GetAsync($"v1/wallets/{id}", token);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            throw new NativeConnectionRefusedException("Privy did not authorize the wallet metadata read.");
        response.EnsureSuccessStatusCode();
        using var content = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var wallet = content.RootElement;
        var address = wallet.GetProperty("address").GetString();
        var chain = wallet.GetProperty("chain_type").GetString();
        if (!string.Equals(wallet.GetProperty("id").GetString(), id, StringComparison.Ordinal) ||
            address is not { Length: > 0 and <= 256 } || address.Any(char.IsControl) ||
            chain is not { Length: > 0 and <= 64 } ||
            !chain.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-') ||
            !wallet.GetProperty("created_at").TryGetInt64(out var created) || created <= 0)
            throw new InvalidDataException("Privy did not return the selected wallet metadata.");

        return new NativeRecord(Source, id, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = id,
            ["PrivyWalletId"] = id,
            ["PrivyWalletAddress"] = address,
            ["PrivyWalletChainType"] = chain,
            ["PrivyWalletCreatedUtc"] = DateTimeOffset.FromUnixTimeMilliseconds(created).UtcDateTime
        });
    }

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Selection, HttpClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = Origin,
                MaxResponseContentBufferSize = 64 * 1024
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes(settings.AppId + ":" + settings.AppSecret)));
            client.DefaultRequestHeaders.Add("privy-app-id", settings.AppId);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            return new OASISResult<T>(await read(settings, client, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Privy wallet metadata read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested Privy wallet could not be read.");
        }
    }

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide your Privy app ID, read-only app secret and selected wallet IDs.");
        connection.RequireOnly("appId", "appSecret", "walletIds");
        var appId = connection.Require("appId");
        var appSecret = connection.Require("appSecret");
        if (!IsIdentifier(appId) || appSecret.Length > 4096 || appSecret.Any(ch => ch > 126 || ch < 33))
            throw new NativeConnectionRefusedException("Provide a valid Privy app ID and read-only app secret.");

        var raw = connection.Require("walletIds");
        if (raw.Length > 1200)
            throw new NativeConnectionRefusedException("Choose up to eight Privy wallet IDs.");
        var ids = raw.Split(',', StringSplitOptions.TrimEntries);
        if (ids.Length is < 1 or > 8 || ids.Any(id => !IsIdentifier(id) || id.StartsWith("ext_wal_", StringComparison.Ordinal)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            throw new NativeConnectionRefusedException("Choose one to eight distinct Privy-issued wallet IDs.");

        Array.Sort(ids, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(appId + "/" + string.Join(',', ids))));
        return new Selection(appId, appSecret, ids, scope);
    }

    private static bool IsIdentifier(string value) => value.Length is > 0 and <= 128 &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-');

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string AppId, string AppSecret, string[] WalletIds, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor is null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset < 1 || offset >= WalletIds.Length)
                throw new ArgumentException("The wallet cursor does not belong to this selection.");
            return offset;
        }
    }
}
