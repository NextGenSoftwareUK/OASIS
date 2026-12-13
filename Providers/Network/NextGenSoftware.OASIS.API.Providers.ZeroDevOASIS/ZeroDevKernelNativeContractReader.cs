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
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS;

/// <summary>Reads finalized public metadata for the reviewed ZeroDev Kernel v3.3 deployments on Base.</summary>
public sealed class ZeroDevKernelNativeContractReader : INativeDataQueryProvider
{
    internal const string Source = "zerodev-kernel-v3.3/base";
    private static readonly Uri Endpoint = new("https://mainnet.base.org/");
    private const string GenesisHash = "0xf712aa9241cc24369b143cf6dce85f0902a9731e70d66818a3a5845b296c73dd";
    private const string Kernel = "0xd6cedde84be40893d153be9d467cd6ad37875b28";
    private static readonly IReadOnlyDictionary<string, string> Contracts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["kernel"] = Kernel,
        ["factory"] = "0x2577507b78c2008ff367261cb6285d44ba5ef2e9",
        ["meta-factory"] = "0xd703aae79538628d27099b8c4f621be4ccd142d5"
    };;
    public ProviderType NativeDataProviderType => ProviderType.ZeroDevOASIS;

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
            await ReadContractsAsync(reader, settings.Contracts[..1], token);
            return [new NativeDataSource(Source, "public ZeroDev Kernel v3.3 contracts")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the ZeroDev Kernel v3.3 source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Contracts.Length, start + pageSize);
            var records = await ReadContractsAsync(reader, settings.Contracts[start..end], token);
            var next = end < settings.Contracts.Length ? settings.Scope + ":" + Number(end) : null;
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
        Func<Settings, ReviewedEvmReadClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Capture(connection);
            using var reader = new ReviewedEvmReadClient(NativeConnectionGuard.CreateGuardedHttpHandler());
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
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The ZeroDev Kernel contract read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or HttpRequestException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested ZeroDev Kernel contract could not be read.");
        }
    }

    private static async Task<IReadOnlyList<NativeRecord>> ReadContractsAsync(ReviewedEvmReadClient reader,
        IReadOnlyList<string> keys, CancellationToken token)
    {
        await reader.VerifyChainAsync(Endpoint, "0x2105", GenesisHash, token);
        var block = await reader.ReadFinalizedBlockAsync(Endpoint, token);
        await reader.VerifyCanonicalBlockAsync(Endpoint, block, token);
        var records = new List<NativeRecord>(keys.Count);
        foreach (var key in keys)
        {
            var address = Contracts[key];
            var code = await reader.ReadDeployedCodeAsync(Endpoint, address, block, token);
            var fields = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = "ZeroDev Kernel v3.3 " + key,
                ["ZeroDevContractRole"] = key,
                ["ZeroDevContractAddress"] = address,
                ["ZeroDevCodeSha256"] = Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(code[2..]))),
                ["ZeroDevBlockHash"] = block.Hash,
                ["ZeroDevBlockNumber"] = block.Number
            };
            if (key == "factory")
            {
                var word = await reader.ReadAbiWordAsync(Endpoint, address, "0x5c60da1b", block, token);
                if (word != "0x" + new string('0', 24) + Kernel[2..])
                    throw new InvalidDataException("The live ZeroDev factory implementation differs from the reviewed Kernel release.");
                fields["ZeroDevKernelImplementation"] = Kernel;
            }
            records.Add(new NativeRecord(Source, key, fields));
        }
        return records;
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection is null)
            throw new NativeConnectionRefusedException("Provide exact reviewed ZeroDev Kernel v3.3 contract keys.");
        connection.RequireOnly("contracts");
        var raw = connection.Require("contracts");
        if (raw.Length > 64)
            throw new NativeConnectionRefusedException("Provide at most three reviewed ZeroDev Kernel v3.3 contract keys.");
        var contracts = raw.Split(',', StringSplitOptions.TrimEntries);
        if (contracts.Length is < 1 or > 3 || contracts.Any(item => !Contracts.ContainsKey(item)) ||
            contracts.Distinct(StringComparer.Ordinal).Count() != contracts.Length)
            throw new NativeConnectionRefusedException("Choose distinct factory, kernel or meta-factory contract keys.");
        Array.Sort(contracts, StringComparer.Ordinal);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", contracts))));
        return new Settings(contracts, scope);
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(string[] Contracts, string Scope)
    {
        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Contracts.Length)
                throw new ArgumentException("The ZeroDev Kernel cursor does not belong to this source selection.");
            return offset;
        }
    }
}
