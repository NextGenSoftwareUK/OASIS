#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Amazon;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS
{
    /// <summary>
    /// Native data import: reads another application's DynamoDB tables with credentials the caller supplies (never the
    /// server's own). Each table is a source and each item a record keyed by its primary key. There is no configured store.
    /// </summary>
    public partial class DynamoDBOASIS : INativeDataImportProvider
    {
        private const int MaximumNativePage = 500;
        private static readonly string[] NativeConnectionSettings =
            { "region", "accountId", "accessKeyId", "secretAccessKey", "sessionToken", "tables", "endpoint" };
        private static readonly Regex NativeRegion = new Regex("^[a-z]{2}(-[a-z]+)+-[0-9]{1,2}$", RegexOptions.CultureInvariant);
        private static readonly Regex NativeAccount = new Regex("^[0-9]{12}$", RegexOptions.CultureInvariant);

        public Core.Enums.ProviderType NativeDataProviderType => ProviderType.Value;

        public string DescribeNativeConnection(NativeConnection connection)
        {
            if (connection == null) return null!;
            var target = NativeTarget.Parse(connection);
            return $"dynamodb://{target.Region}/{target.AccountId}";
        }

        public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<IReadOnlyList<NativeDataSource>>();
            try
            {
                var target = NativeTarget.Require(connection);
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var names = new List<string>();
                string? after = null;
                do
                {
                    var page = await client.ListTablesAsync(new ListTablesRequest { ExclusiveStartTableName = after }, cancellationToken)
                        .ConfigureAwait(false);
                    names.AddRange(page.TableNames.Where(target.Allows));
                    after = page.LastEvaluatedTableName;
                } while (!string.IsNullOrEmpty(after));
                var sources = new List<NativeDataSource>();
                foreach (var name in names.OrderBy(name => name, StringComparer.Ordinal))
                {
                    var table = await DescribeNativeTableAsync(client, target, name, cancellationToken).ConfigureAwait(false);
                    // DynamoDB refreshes ItemCount about every six hours, so it is an estimate.
                    sources.Add(new NativeDataSource(name, "table", table.ItemCount));
                }
                result.Result = sources;
                result.Message = $"{sources.Count} DynamoDB tables in {target.Region}.";
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, "Listing DynamoDB tables failed", "NATIVE_IMPORT_LIST_FAILED");
            }
            return result;
        }

        public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default)
        {
            var result = new OASISResult<NativeRecordPage>();
            try
            {
                if (pageSize < 1) throw new ArgumentException("Page size must be at least 1.");
                var target = NativeTarget.Require(connection);
                if (sourceName == null || !target.Allows(sourceName))
                    throw new ArgumentException($"'{sourceName}' is not an importable table of this connection.");
                using var client = await ConnectNativeAsync(target, connection, cancellationToken).ConfigureAwait(false);
                var table = await DescribeNativeTableAsync(client, target, sourceName, cancellationToken).ConfigureAwait(false);
                var keys = table.KeySchema.OrderBy(key => key.KeyType == KeyType.HASH ? 0 : 1).Select(key => key.AttributeName).ToList();
                var types = table.AttributeDefinitions.ToDictionary(item => item.AttributeName, item => item.AttributeType.Value,
                    StringComparer.Ordinal);
                var start = continuationToken == null ? null : ReadNativeToken(continuationToken, keys, types);

                var items = new List<Dictionary<string, AttributeValue>>();
                Dictionary<string, AttributeValue>? last;
                do
                {
                    var request = new ScanRequest
                    {
                        TableName = sourceName, Limit = Math.Min(pageSize, MaximumNativePage), ConsistentRead = true
                    };
                    if (start != null) request.ExclusiveStartKey = start;
                    var page = await client.ScanAsync(request, cancellationToken).ConfigureAwait(false);
                    items = page.Items ?? new List<Dictionary<string, AttributeValue>>();
                    last = page.LastEvaluatedKey is { Count: > 0 } ? page.LastEvaluatedKey : null;
                    start = last;
                    // A response may carry no items yet more to read; never hand back an empty page with a token.
                } while (items.Count == 0 && last != null);

                var records = items.Select(item => new NativeRecord(sourceName,
                    JsonSerializer.Serialize(keys.Select(key => KeyText(item[key]))),
                    item.ToDictionary(field => field.Key, field => NativeValue(field.Value), StringComparer.Ordinal))).ToList();
                var token = last == null ? null : JsonSerializer.Serialize(keys.Select(key => KeyText(last[key])));
                result.Result = new NativeRecordPage(records, token!);
            }
            catch (Exception cause) when (IsNativeFailure(cause, cancellationToken))
            {
                NativeFailure(result, connection, cause, $"Reading DynamoDB table '{sourceName}' failed", "NATIVE_IMPORT_READ_FAILED");
            }
            return result;
        }

        private static async Task<AmazonDynamoDBClient> ConnectNativeAsync(NativeTarget target, NativeConnection connection,
            CancellationToken cancellationToken)
        {
            var config = new AmazonDynamoDBConfig { Timeout = NativeImportOptions.ReadTimeout, MaxErrorRetry = 1, AllowAutoRedirect = false };
            if (target.Endpoint == null)
            {
                config.RegionEndpoint = RegionEndpoint.GetBySystemName(target.Region);
            }
            else
            {
                await NativeConnectionGuard.EnsurePublicHostAsync(target.Endpoint.DnsSafeHost, cancellationToken).ConfigureAwait(false);
                config.ServiceURL = target.Endpoint.ToString();
                config.AuthenticationRegion = target.Region;
                // A caller's endpoint: connections resolve it through the guard and go to the checked addresses only.
                config.HttpClientFactory = new GuardedAwsHttpClientFactory();
            }
            var id = connection.Require("accessKeyId");
            var secret = connection.Require("secretAccessKey");
            var session = connection.Optional("sessionToken");
            AWSCredentials credentials = session == null ? new BasicAWSCredentials(id, secret) : new SessionAWSCredentials(id, secret, session);
            return new AmazonDynamoDBClient(credentials, config);
        }

        private static async Task<TableDescription> DescribeNativeTableAsync(AmazonDynamoDBClient client, NativeTarget target, string name,
            CancellationToken cancellationToken)
        {
            var table = (await client.DescribeTableAsync(new DescribeTableRequest { TableName = name }, cancellationToken)
                .ConfigureAwait(false)).Table;
            // The account is part of every imported record's identity, so it must be the one the table really belongs to.
            var arn = (table.TableArn ?? "").Split(':');
            if (target.Endpoint == null && (arn.Length < 6 || arn[4] != target.AccountId))
                throw new NativeConnectionRefusedException($"Table '{name}' does not belong to account {target.AccountId}.");
            return table;
        }

        private static Dictionary<string, AttributeValue> ReadNativeToken(string token, IReadOnlyList<string> keys,
            IReadOnlyDictionary<string, string> types)
        {
            var values = JsonSerializer.Deserialize<string[]>(token);
            if (values == null || values.Length != keys.Count || values.Any(value => value == null))
                throw new ArgumentException("The continuation token does not belong to this table.");
            return keys.Select((key, index) => (key, value: types[key] switch
            {
                "N" => new AttributeValue { N = values[index] },
                "B" => new AttributeValue { B = new MemoryStream(Convert.FromBase64String(values[index])) },
                _ => new AttributeValue { S = values[index] }
            })).ToDictionary(pair => pair.key, pair => pair.value, StringComparer.Ordinal);
        }

        private static string KeyText(AttributeValue value) =>
            value.S ?? value.N ?? Convert.ToBase64String(value.B.ToArray());

        private static object NativeValue(AttributeValue value)
        {
            if (value.S != null) return value.S;
            if (value.N != null)
            {
                if (long.TryParse(value.N, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole)) return whole;
                if (decimal.TryParse(value.N, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact)) return exact;
                return value.N;
            }
            if (value.IsBOOLSet) return value.BOOL;
            if (value.NULL) return null!;
            if (value.B != null) return Convert.ToBase64String(value.B.ToArray());
            return JsonSerializer.Serialize(NativeJson(value));
        }

        private static object? NativeJson(AttributeValue value)
        {
            if (value.IsMSet) return value.M.ToDictionary(pair => pair.Key, pair => NativeJson(pair.Value), StringComparer.Ordinal);
            if (value.IsLSet) return value.L.Select(NativeJson).ToList();
            if (value.SS is { Count: > 0 }) return value.SS.OrderBy(item => item, StringComparer.Ordinal).ToList();
            if (value.NS is { Count: > 0 }) return value.NS.ToList();
            if (value.BS is { Count: > 0 }) return value.BS.Select(item => Convert.ToBase64String(item.ToArray())).ToList();
            return NativeValue(value);
        }

        private static bool IsNativeFailure(Exception cause, CancellationToken cancellationToken) =>
            cause is AmazonServiceException or AmazonClientException or InvalidOperationException or ArgumentException or FormatException
                or JsonException or System.Net.Http.HttpRequestException or System.IO.IOException or KeyNotFoundException
                || cause is OperationCanceledException && !cancellationToken.IsCancellationRequested;

        private static void NativeFailure<T>(OASISResult<T> result, NativeConnection? connection, Exception cause, string action, string code)
        {
            var refused = NativeConnectionGuard.IsRefusal(cause);
            var text = refused ? NativeConnectionGuard.Explain(cause) : cause.Message;
            var message = connection?.Redact(text, "secretAccessKey", "sessionToken") ?? text;
            OASISErrorHandling.HandleError(ref result, refused ? message : $"{action}: {message}");
            result.ErrorCode = refused ? "NATIVE_IMPORT_CONNECTION_REFUSED" : code;
        }

        private sealed record NativeTarget(string Region, string AccountId, Uri? Endpoint, string[] Tables)
        {
            /// <summary>OASIS's own tables are never read.</summary>
            public bool Allows(string name) => !name.StartsWith("Oasis", StringComparison.OrdinalIgnoreCase)
                && (Tables.Length == 0 || Tables.Contains(name, StringComparer.Ordinal));

            public static NativeTarget Require(NativeConnection? connection) => connection == null
                ? throw new NativeConnectionRefusedException("DynamoDB native import has no configured store: send a connection.")
                : Parse(connection);

            public static NativeTarget Parse(NativeConnection connection)
            {
                connection.RequireOnly(NativeConnectionSettings);
                var region = connection.Require("region");
                if (!NativeRegion.IsMatch(region))
                    throw new NativeConnectionRefusedException("'region' must be an AWS region such as eu-west-2.");
                var account = connection.Require("accountId");
                if (!NativeAccount.IsMatch(account))
                    throw new NativeConnectionRefusedException("'accountId' must be the 12-digit AWS account that owns the tables.");
                Uri? endpoint = null;
                var text = connection.Optional("endpoint");
                // Another endpoint is only for a local DynamoDB on a development machine.
                if (text != null && (!NativeConnectionGuard.AllowPrivate || !Uri.TryCreate(text, UriKind.Absolute, out endpoint)))
                    throw new NativeConnectionRefusedException("'endpoint' is not accepted: name a region.");
                return new NativeTarget(region, account, endpoint,
                    (connection.Optional("tables") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }
    }
}
