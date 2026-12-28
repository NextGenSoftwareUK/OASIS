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

namespace NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS;

public partial class OpenSearchOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public static OpenSearchOASIS ForOwnedSandboxQueries(string key, string certificateHash, Guid probeId)
        => new OwnedSandboxReadSource(key, certificateHash, probeId);

    private sealed class OwnedSandboxReadSource(string key, string certificateHash, Guid probeId) :
        OpenSearchOASIS(CreateClient(certificateHash), "https://opensearch:9200", "oasisreader", key), ICosmicReadOnlyQueryActivation, IDisposable
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(8));
                using var request = new HttpRequestMessage(HttpMethod.Get,
                    $"{_baseUrl}/oasis_holons/_doc/{probeId:D}");
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                response.EnsureSuccessStatusCode();
                using var document = await ReadNativeResponseAsync(response, 65536, deadline.Token);
                var point = document.RootElement;
                if (point.GetProperty("_id").GetString() != probeId.ToString("D") ||
                    point.GetProperty("_index").GetString() != "oasis_holons" || !point.GetProperty("found").GetBoolean())
                    throw new InvalidDataException("The native OpenSearch document differed from the probe identity.");
                var source = point.GetProperty("_source");
                var row = JsonSerializer.Deserialize<Holon>(source.GetRawText(), _jsonOpts);
                if (row == null || row.Id != probeId || !row.IsPublic || row.IsDeleted)
                    throw new InvalidDataException("The native OpenSearch teaching record did not match its exact public identity.");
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
                    Message = "The owned OpenSearch query source could not be activated."
                };
            }
        }

        private static HttpClient CreateClient(string certificateHash)
        {
            var expected = Convert.FromHexString(certificateHash);
            return new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false, UseProxy = false,
                ServerCertificateCustomValidationCallback = (request, certificate, _, _) =>
                    request.RequestUri is { Host: "opensearch", Port: 9200 } && certificate != null &&
                    System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected,
                        certificate.GetCertHash(System.Security.Cryptography.HashAlgorithmName.SHA256))
            });
        }

        public void Dispose() => _http.Dispose();
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.OpenSearchOASIS;
    public CosmicQueryCapabilities QueryCapabilities => OpenSearchCqlCompiler.Capabilities;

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
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit OpenSearch target required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "Result budget must be between 1 and 10,000.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            // The authorized catalogue comes from scope and read access; content compiles to the search body.
            var scope = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (scope.IsError) return Error(scope.ErrorCode, scope.Message);
            var shape = OpenSearchCqlCompiler.CompileSearch(plan.Query, QueryProviderType, Array.Empty<Guid>());
            if (shape.IsError) return Error(shape.ErrorCode, shape.Message);
            var catalogue = OpenSearchCqlCompiler.Compile(scope.Result, QueryProviderType);
            if (catalogue.IsError) return Error(catalogue.ErrorCode, catalogue.Message);
            // Identity-only selections keep the real-time multi-get (it also serves pre-content documents).
            var selected = OpenSearchCqlCompiler.Compile(plan.Query, QueryProviderType);
            if (IsVersionControlEnabled) return Error("CQL_CAPABILITY_UNSUPPORTED", "Version-control mode needs a verified revision query policy.");
            cancellationToken.ThrowIfCancellationRequested();
            if (selected.IsError)
            {
                if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the configured OpenSearch indices before querying.");
                return await ExecuteContentQueryAsync(plan, catalogue.Result, maximumResults, cancellationToken);
            }
            if (!IsProviderActivated)
                return Error("CQL_PROVIDER_INACTIVE", "Activate the configured OpenSearch indices before querying.");

            var rows = new Dictionary<Guid, IHolon>();
            if (selected.Result.Count != 0)
            {
                // One real-time native multi-get over admitted IDs; never a search/index scan.
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/oasis_holons/_mget")
                {
                    Content = new StringContent(JsonSerializer.Serialize(new {
                        ids = selected.Result.Select(id => id.ToString("D")).ToArray()
                    }), Encoding.UTF8, "application/json")
                };
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                using var document = await ReadNativeResponseAsync(response, 4 * 1024 * 1024, cancellationToken);
                var records = document.RootElement.GetProperty("docs");
                if (records.ValueKind != JsonValueKind.Array || records.GetArrayLength() != selected.Result.Count)
                    throw new InvalidDataException("Native multi-get must account for every selected identity.");
                var seen = new HashSet<Guid>();
                foreach (var record in records.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var key = record.GetProperty("_id").GetString();
                    if (!Guid.TryParseExact(key, "D", out var id) || key != id.ToString("D") ||
                        !selected.Result.Contains(id) || !seen.Add(id) ||
                        record.GetProperty("_index").GetString() != "oasis_holons" || record.TryGetProperty("error", out _))
                        throw new InvalidDataException("Native identity/index differs from admitted catalogue or has an item error.");
                    if (!record.GetProperty("found").GetBoolean()) continue;
                    if (record.GetProperty("_version").GetInt64() < 1)
                        throw new InvalidDataException("Native document revision missing.");
                    var source = record.GetProperty("_source");
                    var row = JsonSerializer.Deserialize<Holon>(source.GetRawText(), _jsonOpts);
                    if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                        throw new InvalidDataException("Native holon differs from read authority.");
                    if (source.GetProperty("isDeleted").GetBoolean() || row.IsDeleted) continue;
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
        { return Error("CQL_QUERY_CANCELLED", "OpenSearch query cancelled; no partial rows published.", cause); }
        catch (NativePayloadLimitException cause)
        { return Error("CQL_QUERY_LIMIT", "Complete native response exceeds 4 MiB.", cause); }
        catch (Exception cause)
        { return Error("CQL_QUERY_FAILED", "Native OpenSearch query failed; no partial rows published.", cause); }
    }

    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan,
        IReadOnlyList<Guid> catalogue, int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        if (catalogue.Count == 0) return new(Array.AsReadOnly(Array.Empty<IHolon>())) { IsLoaded = true };
        // Documents written before the CQL content fields (or with unindexed text) would be silently missed: refuse.
        using (var count = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/{IdxHolons}/_count")
            { Content = new StringContent(OpenSearchCqlCompiler.CompileReadinessCount(catalogue).ToJsonString(), Encoding.UTF8, "application/json") })
        {
            using var counted = await _http.SendAsync(count, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            counted.EnsureSuccessStatusCode();
            using var total = await ReadNativeResponseAsync(counted, 64 * 1024, cancellationToken);
            if (total.RootElement.GetProperty("count").GetInt64() != 0)
                return Error("CQL_CONTENT_INDEX_INCOMPLETE", "Some authorized holons predate the OpenSearch CQL content fields or exceed the indexed text length; re-save them before content queries.");
        }
        var body = OpenSearchCqlCompiler.CompileSearch(plan.Query, QueryProviderType, catalogue);
        if (body.IsError) return Error(body.ErrorCode, body.Message);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/{IdxHolons}/_search")
            { Content = new StringContent(body.Result.ToJsonString(), Encoding.UTF8, "application/json") };
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await ReadNativeResponseAsync(response, 4 * 1024 * 1024, cancellationToken);
        var admitted = new HashSet<Guid>(catalogue);
        var rows = new List<IHolon>();
        foreach (var hit in document.RootElement.GetProperty("hits").GetProperty("hits").EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = hit.GetProperty("_id").GetString();
            if (!Guid.TryParseExact(key, "D", out var id) || key != id.ToString("D") || !admitted.Contains(id)
                || hit.GetProperty("_index").GetString() != IdxHolons)
                throw new InvalidDataException("Native search returned a document outside the authorized catalogue.");
            var source = hit.GetProperty("_source");
            var row = DecodeDocument<Holon>(source);
            if (row == null || row.Id != id || source.TryGetProperty("isDeleted", out var deleted) && deleted.ValueKind == JsonValueKind.True
                || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native holon differs from read authority.");
            row.Children = Array.Empty<IHolon>();
            rows.Add(row);
        }
        if (rows.Count > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
        var page = rows.ToArray();
        return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
    }
}
