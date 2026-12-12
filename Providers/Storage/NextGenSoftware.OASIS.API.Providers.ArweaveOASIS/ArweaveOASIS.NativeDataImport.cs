using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ArweaveOASIS;

/// <summary>
/// Reads the transactions a wallet has published to Arweave so NativeDataImportManager can holonize them. A caller-supplied
/// <see cref="NativeConnection"/> names the gateway (<c>gatewayUrl</c>) and the wallets (<c>owners</c>); each wallet is a
/// source and each of its transactions a record keyed by transaction id, paged oldest first with the gateway's own cursor.
/// Records hold the transaction's header (tags, size, block), not its data. A connection is required.
/// </summary>
public partial class ArweaveOASIS : INativeDataImportProvider
{
    private const int GatewayPageLimit = 100;
    private const int MaximumResponseBytes = 8 * 1024 * 1024;
    private static readonly Regex OwnerPattern = new Regex("^[A-Za-z0-9_-]{43}$", RegexOptions.CultureInvariant);
    private static readonly string[] ConnectionSettings = { "gatewayUrl", "owners" };

    private const string Query = "query($owners:[String!],$first:Int,$after:String){transactions(owners:$owners,first:$first,after:$after,sort:HEIGHT_ASC)" +
        "{pageInfo{hasNextPage}edges{cursor node{id tags{name value}data{size type}block{height timestamp}}}}}";

    /// <summary>The handler used to reach a caller's gateway. Replaced in tests; by default it checks every address before connecting.</summary>
    internal Func<HttpMessageHandler> NativeConnectionHandler { get; set; } = NativeConnectionGuard.CreateGuardedHttpHandler;

    public API.Core.Enums.ProviderType NativeDataProviderType => API.Core.Enums.ProviderType.ArweaveOASIS;

    public string DescribeNativeConnection(NativeConnection connection) =>
        connection == null ? null : "arweave://" + ParseNativeConnection(connection).Gateway.Authority.ToLowerInvariant();

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null,
        CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
        try
        {
            // The gateway does not count a wallet's transactions, so no estimate is offered.
            var sources = ParseNativeConnection(connection).Owners.Select(owner => new NativeDataSource(owner, "wallet", null)).ToList();
            result.Result = sources;
            result.Message = $"{sources.Count} Arweave wallets.";
        }
        catch (InvalidOperationException cause)
        {
            OASISErrorHandling.HandleError(ref result, $"Listing Arweave wallets failed: {NativeConnectionGuard.Explain(cause)}", cause);
            result.ErrorCode = "NATIVE_IMPORT_UNAVAILABLE";
        }
        return Task.FromResult(result);
    }

    public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
        NativeConnection connection = null, CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<NativeRecordPage>();
        try
        {
            if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
            var (gateway, owners) = ParseNativeConnection(connection);
            if (!owners.Contains(sourceName, StringComparer.Ordinal))
                throw new ArgumentException($"'{sourceName}' is not a wallet of this connection.");

            var body = JsonSerializer.Serialize(new
            {
                query = Query,
                variables = new { owners = new[] { sourceName }, first = Math.Min(pageSize, GatewayPageLimit), after = continuationToken }
            });
            using var http = new HttpClient(NativeConnectionHandler(), disposeHandler: true)
            {
                Timeout = NativeImportOptions.ReadTimeout,
                MaxResponseContentBufferSize = MaximumResponseBytes
            };
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(new Uri(gateway, "graphql"), content, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"The gateway answered {(int)response.StatusCode} to the transaction query.");

            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
            result.Result = ReadPage(sourceName, document.RootElement);
        }
        catch (Exception cause) when (cause is InvalidOperationException or InvalidDataException or ArgumentException or HttpRequestException
            or JsonException or KeyNotFoundException || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            OASISErrorHandling.HandleError(ref result, $"Reading Arweave wallet '{sourceName}' failed: {NativeConnectionGuard.Explain(cause)}", cause);
            result.ErrorCode = cause is NativeConnectionRefusedException ? "NATIVE_IMPORT_UNAVAILABLE" : "NATIVE_IMPORT_READ_FAILED";
        }
        return result;
    }

    private static NativeRecordPage ReadPage(string owner, JsonElement root)
    {
        // GraphQL reports failures in a 200 response; a partial answer must not look like a complete page.
        if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            throw new InvalidDataException("The gateway reported an error for the transaction query.");
        var transactions = root.GetProperty("data").GetProperty("transactions");
        var records = new List<NativeRecord>();
        string cursor = null;
        foreach (var edge in transactions.GetProperty("edges").EnumerateArray())
        {
            cursor = edge.GetProperty("cursor").GetString();
            var node = edge.GetProperty("node");
            var data = node.GetProperty("data");
            var block = node.GetProperty("block");
            var mined = block.ValueKind == JsonValueKind.Object;
            records.Add(new NativeRecord(owner, node.GetProperty("id").GetString(), new Dictionary<string, object>
            {
                ["tags"] = node.GetProperty("tags").GetRawText(),
                ["contentType"] = data.GetProperty("type").GetString(),
                ["dataSize"] = long.Parse(data.GetProperty("size").GetString(), System.Globalization.CultureInfo.InvariantCulture),
                ["blockHeight"] = mined ? block.GetProperty("height").GetInt64() : null,
                ["blockTimestamp"] = mined ? block.GetProperty("timestamp").GetInt64() : null
            }));
        }
        var more = transactions.GetProperty("pageInfo").GetProperty("hasNextPage").GetBoolean();
        if (more && string.IsNullOrEmpty(cursor))
            throw new InvalidDataException("The gateway reported more transactions without a cursor to continue from.");
        return new NativeRecordPage(records, more ? cursor : null);
    }

    private static (Uri Gateway, IReadOnlyList<string> Owners) ParseNativeConnection(NativeConnection connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Arweave import needs a connection: gatewayUrl and owners.");
        connection.RequireOnly(ConnectionSettings);
        if (!Uri.TryCreate(connection.Require("gatewayUrl"), UriKind.Absolute, out var gateway) ||
            (gateway.Scheme != Uri.UriSchemeHttps && !(gateway.Scheme == Uri.UriSchemeHttp && gateway.IsLoopback && NativeConnectionGuard.AllowPrivate))
            || !string.IsNullOrEmpty(gateway.UserInfo) || gateway.AbsolutePath != "/" || gateway.Query.Length > 0 || gateway.Fragment.Length > 0)
            throw new NativeConnectionRefusedException("gatewayUrl must be the https origin of an Arweave gateway, for example https://arweave.net/.");
        var owners = connection.Require("owners").Split(',').Select(owner => owner.Trim()).Where(owner => owner.Length > 0)
            .Distinct(StringComparer.Ordinal).ToList();
        if (owners.Count == 0 || owners.Any(owner => !OwnerPattern.IsMatch(owner)))
            throw new NativeConnectionRefusedException("owners must be Arweave wallet addresses (43 characters), comma separated.");
        return (gateway, owners);
    }
}
