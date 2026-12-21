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

namespace NextGenSoftware.OASIS.API.Providers.ProofOfHumanityOASIS;

public sealed class ProofOfHumanityNativeRegistryReader : INativeDataQueryProvider
{
    private const string Source = "registry-observations";
    public ProviderType NativeDataProviderType => ProviderType.ProofOfHumanityOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var selection = Capture(connection);
        return $"proof-of-humanity:ethereum/{selection.EthereumHeight}/gnosis/{selection.GnosisHeight}";
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (reader, selection, token) =>
        {
            await reader.ReadAsync(selection.Addresses.Take(1).ToArray(), selection.Blocks, token);
            return [new NativeDataSource(Source, "Finalized Proof of Humanity registry observations")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (reader, selection, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select registry-observations and a page size from 1 to 1000.");

            var start = selection.Offset(continuationToken);
            var snapshots = await reader.ReadAsync(selection.Addresses, selection.Blocks, token);
            var rows = snapshots.OrderBy(snapshot => snapshot.Chain, StringComparer.Ordinal)
                .SelectMany(snapshot => selection.Addresses.Select(address => new NativeRecord(Source,
                    snapshot.Chain + ":" + address, new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["chain"] = snapshot.Chain,
                        ["address"] = address,
                        ["isHuman"] = snapshot.Records[address],
                        ["blockNumber"] = Convert.ToInt64(snapshot.BlockNumber[2..], 16),
                        ["blockHash"] = snapshot.BlockHash
                    }))).ToArray();
            var page = rows.Skip(start).Take(pageSize).ToArray();
            var end = start + page.Length;
            return new NativeRecordPage(page, end < rows.Length
                ? selection.Scope + ":" + end.ToString(CultureInfo.InvariantCulture) : null);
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
        Func<ProofOfHumanityPublicRegistryReader, Selection, CancellationToken, Task<T>> action, CancellationToken token)
    {
        try
        {
            var selection = Capture(connection);
            using var reader = new ProofOfHumanityPublicRegistryReader();
            return new OASISResult<T>(await action(reader, selection, token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Proof of Humanity registry read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or HttpRequestException or JsonException
            or InvalidOperationException or IOException or KeyNotFoundException or OverflowException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The finalized Proof of Humanity registry observations could not be read.");
        }
    }

    private static Selection Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide addresses and finalized Ethereum and Gnosis heights.");

        connection.RequireOnly("addresses", "ethereumBlock", "gnosisBlock");
        var input = connection.Require("addresses");
        if (input.Length > 8 * 45)
            throw new NativeConnectionRefusedException("Supply one to eight distinct Ethereum addresses.");
        var addresses = input.Split(',', StringSplitOptions.TrimEntries).Select(address => address.ToLowerInvariant()).ToArray();
        if (addresses.Length is < 1 or > 8 || addresses.Any(address => !ProofOfHumanityPublicRegistryReader.IsCanonicalAddress(address))
            || addresses.Distinct(StringComparer.Ordinal).Count() != addresses.Length)
            throw new NativeConnectionRefusedException("Supply one to eight distinct Ethereum addresses.");

        Array.Sort(addresses, StringComparer.Ordinal);
        var ethereum = Height(connection.Require("ethereumBlock"));
        var gnosis = Height(connection.Require("gnosisBlock"));
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            FormattableString.Invariant($"{ethereum}|{gnosis}|{string.Join(",", addresses)}"))));
        return new Selection(addresses, ethereum, gnosis, scope);
    }

    private static long Height(string input) =>
        long.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out var height) && height > 0
            ? height
            : throw new NativeConnectionRefusedException("Finalized heights must be positive decimal integers.");

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Selection(string[] Addresses, long EthereumHeight, long GnosisHeight, string Scope)
    {
        public IReadOnlyDictionary<string, long> Blocks => new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["ethereum"] = EthereumHeight,
            ["gnosis"] = GnosisHeight
        };

        public int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length is < 66 or > 67 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal)
                || !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset)
                || offset <= 0 || offset >= Addresses.Length * 2)
                throw new ArgumentException("The cursor does not belong to this registry selection.");
            return offset;
        }
    }
}
