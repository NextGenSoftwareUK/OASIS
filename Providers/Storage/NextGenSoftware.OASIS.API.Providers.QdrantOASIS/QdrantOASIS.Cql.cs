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
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS;

public partial class QdrantOASIS : ICosmicQueryStorageProvider
{
    public static QdrantOASIS ForOwnedSandboxQueries(string key, Guid probeId)
        => new OwnedSandboxReadSource(key, probeId);

    private sealed class OwnedSandboxReadSource(string key, Guid probeId) :
        QdrantOASIS(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }),
            "http://qdrant:6333", key), ICosmicReadOnlyQueryActivation, IDisposable
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(8));
                using var request = new HttpRequestMessage(HttpMethod.Get,
                    $"{_host}/collections/oasis_holons/points/{probeId:D}");
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                response.EnsureSuccessStatusCode();
                using var document = await ReadNativeResponseAsync(response, 65536, deadline.Token);
                if (!HasOkStatus(document.RootElement))
                    throw new InvalidDataException("The native Qdrant probe did not succeed.");
                var point = document.RootElement.GetProperty("result");
                if (point.GetProperty("id").GetString() != probeId.ToString("D"))
                    throw new InvalidDataException("The native Qdrant point differed from the probe identity.");
                var payload = point.GetProperty("payload");
                if (payload.GetProperty("is_deleted").GetBoolean())
                    throw new InvalidDataException("The native Qdrant probe is deleted.");
                var row = Des<Holon>(payload.GetProperty("data_json").GetString());
                if (row == null || row.Id != probeId || !row.IsPublic || row.IsDeleted)
                    throw new InvalidDataException("The native Qdrant teaching record did not match its exact public identity.");
                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false)
                {
                    IsError = true,
                    ErrorCount = 1,
                    Exception = error,
                    ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned Qdrant query source could not be activated."
                };
            }
        }

        public void Dispose() => _http.Dispose();
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.QdrantOASIS;
    public CosmicQueryCapabilities QueryCapabilities => QdrantCqlCompiler.Capabilities;

    private static async Task<JsonDocument> ReadNativeResponseAsync(HttpResponseMessage response,
        int maximumBytes, CancellationToken cancellation)
    {
        using var stream = await response.Content.ReadAsStreamAsync(cancellation);
        using var body = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(buffer, cancellation)) != 0)
        {
            if (body.Length + count > maximumBytes)
                throw new NativePayloadLimitException();
            body.Write(buffer, 0, count);
        }
        return JsonDocument.Parse(body.ToArray());
    }

    private sealed class NativePayloadLimitException : IOException { }

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100,
        CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? cause = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit Qdrant target required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "Result budget must be between 1 and 10,000.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            // The authorized catalogue comes from scope and read access only; content compiles to a payload filter.
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var shape = QdrantCqlCompiler.CompileFilter(plan.Query, QueryProviderType, Array.Empty<Guid>());
            if (shape.IsError) return Error(shape.ErrorCode, shape.Message);
            var catalogue = QdrantCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            // Identity-only selections keep direct retrieval, which also serves points written before the
            // CQL content fields; anything else needs the native payload filter.
            var selected = QdrantCqlCompiler.Compile(plan.Query, QueryProviderType);
            if (IsVersionControlEnabled) return Error("CQL_CAPABILITY_UNSUPPORTED", "Qdrant history is not implemented.");
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured Qdrant indices before querying.");
            if (selected.IsError)
                return await ExecuteContentQueryAsync(plan, catalogue.Result, maximumResults, cancellationToken);

            var rows = new Dictionary<Guid, IHolon>();
            if (selected.Result.Count != 0)
            {
                // Native retrieval over admitted keys, without vector similarity or scroll.
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{_host}/collections/oasis_holons/points?timeout=15")
                {
                    Content = new StringContent(JsonSerializer.Serialize(new {
                        ids = selected.Result.Select(id => id.ToString("D")).ToArray(), with_payload = true, with_vector = false
                    }), Encoding.UTF8, "application/json")
                };
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                response.EnsureSuccessStatusCode();
                using var document = await ReadNativeResponseAsync(response, 4 * 1024 * 1024, deadline.Token);
                if (!HasOkStatus(document.RootElement)) throw new InvalidDataException("Native Qdrant read failed.");
                var records = document.RootElement.GetProperty("result");
                if (records.ValueKind != JsonValueKind.Array || records.GetArrayLength() > selected.Result.Count)
                    throw new InvalidDataException("Native retrieval exceeds the selected catalogue.");
                var seen = new HashSet<Guid>();
                foreach (var record in records.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var key = record.GetProperty("id").GetString();
                    if (!Guid.TryParseExact(key, "D", out var id) || key != id.ToString("D") ||
                        !selected.Result.Contains(id) || !seen.Add(id))
                        throw new InvalidDataException("Native identity differs from admitted catalogue.");
                    var source = record.GetProperty("payload");
                    var row = Des<Holon>(source.GetProperty("data_json").GetString());
                    if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                        throw new InvalidDataException("Native holon differs from read authority.");
                    if (source.GetProperty("is_deleted").GetBoolean() || row.IsDeleted) continue;
                    row.Children = Array.Empty<IHolon>();
                    rows.Add(id, row);
                }
            }
            var page = selected.Result.Where(rows.ContainsKey).Select(id => rows[id])
                .Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults)
                return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException cause) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "Qdrant query cancelled; no partial rows published.", cause); }
        catch (NativePayloadLimitException cause)
        { return Error("CQL_QUERY_LIMIT", "Complete native response exceeds 4 MiB.", cause); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native Qdrant query failed; no partial rows published.", cause); }
    }

    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan,
        IReadOnlyList<Guid> catalogue, int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (catalogue.Count == 0) return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        // Points written before the CQL content fields would be silently missed: refuse.
        using (var count = new HttpRequestMessage(HttpMethod.Post, $"{_host}/collections/oasis_holons/points/count?timeout=15")
            { Content = new StringContent(QdrantCqlCompiler.CompileReadinessCount(catalogue).ToJsonString(), Encoding.UTF8, "application/json") })
        {
            using var counted = await _http.SendAsync(count, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            counted.EnsureSuccessStatusCode();
            using var total = await ReadNativeResponseAsync(counted, 64 * 1024, deadline.Token);
            if (!HasOkStatus(total.RootElement)) throw new InvalidDataException("Native Qdrant count failed.");
            if (total.RootElement.GetProperty("result").GetProperty("count").GetInt64() != 0)
                return Error("CQL_CONTENT_INDEX_INCOMPLETE", "Some authorized holons predate the Qdrant CQL content fields; re-save them before content queries.");
        }
        var filter = QdrantCqlCompiler.CompileFilter(plan.Query, QueryProviderType, catalogue);
        if (filter.IsError) return Error(filter.ErrorCode, filter.Message);
        // The filter admits only the catalogue (at most 100 ids), so one scroll returns every match.
        var body = new System.Text.Json.Nodes.JsonObject
        {
            ["filter"] = filter.Result, ["limit"] = catalogue.Count, ["with_payload"] = true, ["with_vector"] = false
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_host}/collections/oasis_holons/points/scroll?timeout=15")
            { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        using var document = await ReadNativeResponseAsync(response, 4 * 1024 * 1024, deadline.Token);
        if (!HasOkStatus(document.RootElement)) throw new InvalidDataException("Native Qdrant filtered read failed.");
        var result = document.RootElement.GetProperty("result");
        if (result.TryGetProperty("next_page_offset", out var next) && next.ValueKind != JsonValueKind.Null)
            throw new InvalidDataException("Native filtered read exceeds the authorized catalogue.");
        var admitted = new HashSet<Guid>(catalogue);
        var rows = new SortedDictionary<string, IHolon>(StringComparer.Ordinal);
        foreach (var point in result.GetProperty("points").EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = point.GetProperty("id").GetString();
            if (!Guid.TryParseExact(key, "D", out var id) || key != id.ToString("D") || !admitted.Contains(id))
                throw new InvalidDataException("Native filtered read returned a point outside the authorized catalogue.");
            var stored = point.GetProperty("payload");
            var row = Des<Holon>(stored.GetProperty("data_json").GetString());
            if (row == null || row.Id != id || stored.GetProperty("is_deleted").GetBoolean() || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native holon differs from read authority.");
            row.Children = Array.Empty<IHolon>();
            rows.Add(key, row);
        }
        var page = rows.Values.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
        if (page.Length > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
        cancellationToken.ThrowIfCancellationRequested();
        return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
    }
}
