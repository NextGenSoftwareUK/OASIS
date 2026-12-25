using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DynamoDBOASIS;

public partial class DynamoDBOASIS : ICosmicQueryStorageProvider
{
    public static DynamoDBOASIS ForOwnedSandboxQueries() => new OwnedSandboxReadSource();

    private sealed class OwnedSandboxReadSource() :
        DynamoDBOASIS("sandbox", "sandboxLocal1", "us-east-1", "http://dynamodb:8000"),
        ICosmicReadOnlyQueryActivation, IDisposable
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                var source = (DynamoDBOASIS)this;
                if (source._clientDisposed)
                {
                    source._client = source._createClient();
                    source._clientDisposed = false;
                }
                var table = RequireTableObservation(await source._client.DescribeTableAsync(
                    new DescribeTableRequest { TableName = "OasisHolons" }, cancellationToken));
                if (table.TableName != "OasisHolons" || table.TableStatus != TableStatus.ACTIVE ||
                    table.KeySchema is not { Count: 1 } || table.KeySchema[0].AttributeName != "id" ||
                    table.KeySchema[0].KeyType != KeyType.HASH || table.AttributeDefinitions == null ||
                    table.AttributeDefinitions.Count(key => key.AttributeName == "id" && key.AttributeType == ScalarAttributeType.S) != 1)
                    throw new InvalidDataException("The owned DynamoDB query table requires its active canonical string key.");
                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false) { IsError = true, ErrorCount = 1, Exception = error,
                    ErrorCode = error is OperationCanceledException ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned DynamoDB query source could not be activated." };
            }
        }

        public void Dispose()
        {
            var source = (DynamoDBOASIS)this;
            if (source._clientDisposed) return;
            source._client.Dispose();
            source._clientDisposed = true;
            IsProviderActivated = false;
        }
    }

    public ProviderType QueryProviderType => StorageProviderType;
    public CosmicQueryCapabilities QueryCapabilities => DynamoCqlCompiler.Capabilities;

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        OASISResult<IReadOnlyList<IHolon>> Rows(IHolon[] rows)
            => new(Array.AsReadOnly(rows)) { IsLoaded = true, LoadedCount = rows.Length };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicitly admitted Dynamo/AWS target is required.");
            if (maximumResults < 1 || maximumResults > 10000) return Error("CQL_QUERY_LIMIT", "A result budget between 1 and 10,000 is required.");
            var admitted = QueryCapabilities.AdmitPlan(plan);
            if (admitted.IsError) return Error(admitted.ErrorCode, admitted.Message);
            var compiled = DynamoCqlCompiler.Compile(plan.Query, QueryProviderType);
            if (compiled.IsError)
            {
                // Content predicates: the authorized catalogue comes from scope and read access, the filter from PartiQL.
                var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
                if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
                var catalogue = DynamoCqlCompiler.Compile(scope.Result, QueryProviderType);
                if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
                var filter = DynamoCqlCompiler.CompileNative(plan.Query, QueryProviderType);
                if (filter.IsError) return Error(filter.ErrorCode, filter.Message);
                if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the explicitly configured Dynamo/AWS provider before querying.");
                return await ExecuteContentQueryAsync(plan, catalogue.Result, filter.Result, maximumResults, cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the explicitly configured Dynamo/AWS provider before querying.");
            if (compiled.Result.Count == 0) return Rows(Array.Empty<IHolon>());
            var response = await _client.BatchGetItemAsync(new BatchGetItemRequest {
                RequestItems = new() { ["OasisHolons"] = new KeysAndAttributes {
                    ConsistentRead = true,
                    Keys = compiled.Result.Select(id => new Dictionary<string, AttributeValue> { ["id"] = new() { S = id.ToString("D") } }).ToList() } }
            }, cancellationToken).ConfigureAwait(false);
            if (response == null || response.HttpStatusCode != HttpStatusCode.OK || response.Responses == null
                || response.Responses.Count != 1 || !response.Responses.TryGetValue("OasisHolons", out var items) || items == null)
                throw new InvalidDataException("Native BatchGetItem returned an incomplete acknowledgement.");
            if (response.UnprocessedKeys?.Count > 0)
                return Error("CQL_SOURCE_INCOMPLETE", "Native keys remain unprocessed; no retry or partial result is published.");
            var expected = compiled.Result.ToHashSet(); var records = new Dictionary<Guid, IHolon>(); var bytes = 0;
            foreach (var item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = ReadNativeItemIdentity(item);
                if (!expected.Contains(id) || records.ContainsKey(id)) throw new InvalidDataException("Native selection returned an unexpected or duplicate identity.");
                if (!item.TryGetValue("data_json", out var json) || json.S == null) throw new InvalidDataException("Canonical native payload is absent.");
                bytes = checked(bytes + Encoding.UTF8.GetByteCount(json.S));
                if (bytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "The complete native response exceeds the 4 MiB canonical payload budget.");
                var row = ReadCanonicalIdentity<Holon>(item, id);
                if (!plan.Query.ReadAccess.CanRead(row)) throw new InvalidDataException("Native identity escaped the authorized catalogue.");
                row.Children = Array.Empty<IHolon>();
                records.Add(id, row);
            }
            // Only visibility and paging remain after native indexed key selection.
            // Strong reads are per item; BatchGetItem is not a multi-item snapshot.
            var visible = compiled.Result.Where(id => records.TryGetValue(id, out var row) && !row.IsDeleted).Select(id => records[id]);
            var page = visible.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? compiled.Result.Count).ToArray();
            if (page.Length > maximumResults) return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
            cancellationToken.ThrowIfCancellationRequested(); return Rows(page);
        }
        catch (OperationCanceledException error) { return Error("CQL_QUERY_CANCELLED", "The native query was cancelled.", error); }
        catch (Exception error) { return Error("CQL_QUERY_FAILED", "The native Dynamo/AWS key-set query failed; no partial result returned.", error); }
    }

    private async Task<List<Dictionary<string, AttributeValue>>> ExecutePartiQlAsync(string statement, List<AttributeValue> parameters, CancellationToken cancellationToken)
    {
        var items = new List<Dictionary<string, AttributeValue>>();
        string? next = null;
        do
        {
            var response = await _client.ExecuteStatementAsync(new ExecuteStatementRequest
            { Statement = statement, Parameters = parameters, ConsistentRead = true, NextToken = next }, cancellationToken).ConfigureAwait(false);
            if (response == null || response.HttpStatusCode != HttpStatusCode.OK || response.Items == null)
                throw new InvalidDataException("Native PartiQL returned an incomplete acknowledgement.");
            items.AddRange(response.Items);
            next = response.NextToken;
        } while (!string.IsNullOrEmpty(next));
        return items;
    }

    // Native PartiQL filtering over partition-key chunks of the authorized catalogue. Results keep catalogue order;
    // only that order and the page window are applied afterwards (DynamoDB has no cross-partition ordering).
    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan, IReadOnlyList<Guid> catalogue,
        DynamoCqlCompiler.NativeFilter filter, int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        var records = new Dictionary<Guid, IHolon>(); var bytes = 0;
        foreach (var chunk in catalogue.Chunk(50))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var keys = chunk.Select(id => new AttributeValue { S = id.ToString() }).ToList();
            var list = "[" + string.Join(", ", keys.Select(_ => "?")) + "]";
            // Items written before the CQL attributes would be silently missed, so they refuse the query.
            var pending = await ExecutePartiQlAsync("SELECT id FROM \"OasisHolons\" WHERE id IN " + list + " AND (cql_version IS MISSING OR cql_version < " + DynamoCqlContent.Version + ")", keys, cancellationToken).ConfigureAwait(false);
            if (pending.Count != 0)
                return Error("CQL_CONTENT_INDEX_INCOMPLETE", "Some authorized holons predate the DynamoDB CQL attributes; re-save them before content queries.");
            var items = await ExecutePartiQlAsync("SELECT * FROM \"OasisHolons\" WHERE id IN " + list + " AND is_deleted = false AND " + filter.Where,
                keys.Concat(filter.Parameters).ToList(), cancellationToken).ConfigureAwait(false);
            var expected = chunk.ToHashSet();
            foreach (var item in items)
            {
                var id = ReadNativeItemIdentity(item);
                if (!expected.Contains(id) || records.ContainsKey(id)) throw new InvalidDataException("Native selection returned an unexpected or duplicate identity.");
                if (!item.TryGetValue("data_json", out var json) || json.S == null) throw new InvalidDataException("Canonical native payload is absent.");
                bytes = checked(bytes + Encoding.UTF8.GetByteCount(json.S));
                if (bytes > 4 * 1024 * 1024) return Error("CQL_QUERY_LIMIT", "The complete native response exceeds the 4 MiB canonical payload budget.");
                var row = ReadCanonicalIdentity<Holon>(item, id);
                if (row.IsDeleted || !plan.Query.ReadAccess.CanRead(row)) throw new InvalidDataException("Native identity escaped the authorized catalogue.");
                row.Children = Array.Empty<IHolon>();
                records.Add(id, row);
            }
        }
        var page = catalogue.Where(records.ContainsKey).Select(id => records[id]).Skip(plan.Query.Offset).Take(plan.Query.Limit ?? catalogue.Count).ToArray();
        if (page.Length > maximumResults) return Error("CQL_QUERY_LIMIT", "The complete page exceeds the result budget.");
        return new(Array.AsReadOnly(page)) { IsLoaded = true, LoadedCount = page.Length };
    }
}
