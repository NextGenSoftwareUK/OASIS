using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PouchDBOASIS;

public partial class PouchDBOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider, ICosmicReadOnlyQueryActivation
{
    public ProviderType QueryProviderType => Core.Enums.ProviderType.PouchDBOASIS;
    public CosmicQueryCapabilities QueryCapabilities => CouchDBOASIS.CouchDbCqlCompiler.Capabilities;
    private sealed class QueryPayloadLimitException : IOException { }

    private static void ValidateUniqueProperties(JsonElement document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.EnumerateObject())
            if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate native document property.");
    }

    private static async Task<byte[]> ReadQueryBodyAsync(HttpResponseMessage response, int maximumBytes, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength is long size && size > maximumBytes)
            throw new QueryPayloadLimitException();
        using var input = await response.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(buffer, token)) != 0)
        {
            if (output.Length + read > maximumBytes) throw new QueryPayloadLimitException();
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{_base}/{DbHolons}");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await ReadQueryBodyAsync(response, 64 * 1024, deadline.Token));
            ValidateUniqueProperties(document.RootElement);
            if (document.RootElement.GetProperty("db_name").GetString() != DbHolons)
                throw new InvalidDataException("Existing PouchDB database identity differs.");
            cancellationToken.ThrowIfCancellationRequested();
            IsProviderActivated = true;
            return new(true);
        }
        catch (Exception error)
        {
            return new() { IsError = true, ErrorCount = 1,
                ErrorCode = error is OperationCanceledException ? "CQL_QUERY_CANCELLED" : "CQL_QUERY_SOURCE_UNAVAILABLE",
                Message = "PouchDB query activation did not verify the existing database.", Exception = error };
        }
    }

    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan, int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message, Exception? error = null)
            => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = error };
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE", "One explicit PouchDB target required.");
            if (maximumResults < 1 || maximumResults > 10000)
                return Error("CQL_QUERY_LIMIT", "Result budget must be between 1 and 10,000.");
            var admission = QueryCapabilities.AdmitPlan(plan);
            if (admission.IsError) return Error(admission.ErrorCode, admission.Message);
            // The authorized catalogue comes from scope and read access only; content predicates compile to Mango.
            var source = CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if (source.IsError) return Error(source.ErrorCode, source.Message);
            var shape = CouchDBOASIS.CouchDbCqlCompiler.CompileFind(plan.Query, QueryProviderType, Array.Empty<Guid>(), camelCaseTopLevel: true);
            if (shape.IsError) return Error(shape.ErrorCode, shape.Message);
            var catalogueKeys = BoundedIdentityCqlCompiler.Compile(source.Result, QueryProviderType, QueryProviderType);
            if (catalogueKeys.IsError) return Error(catalogueKeys.ErrorCode, catalogueKeys.Message);
            var selected = BoundedIdentityCqlCompiler.Compile(plan.Query, QueryProviderType, QueryProviderType);
            if (IsVersionControlEnabled) return Error("CQL_CAPABILITY_UNSUPPORTED", "PouchDB historical CQL reads are not implemented.");
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsProviderActivated) return Error("CQL_PROVIDER_INACTIVE", "Activate the existing PouchDB query database first.");
            if (selected.IsError)
                return await ExecuteContentQueryAsync(plan, catalogueKeys.Result.Where(id => plan.Query.ReadAccess.CanRead(id, false, Guid.Empty)).ToArray(),
                    maximumResults, cancellationToken);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            var rows = new List<IHolon>();
            long bytes = 0;
            foreach (var id in selected.Result.Where(id => plan.Query.ReadAccess.CanRead(id, false, Guid.Empty)))
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"{_base}/{DbHolons}/{id:D}?conflicts=true");
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    var absenceBytes = await ReadQueryBodyAsync(response, 64 * 1024, deadline.Token);
                    bytes += absenceBytes.Length;
                    if (bytes > 4 * 1024 * 1024) throw new QueryPayloadLimitException();
                    using var absent = JsonDocument.Parse(absenceBytes);
                    ValidateUniqueProperties(absent.RootElement);
                    if (absent.RootElement.GetProperty("error").GetString() != "not_found" ||
                        !absent.RootElement.TryGetProperty("reason", out var reason) ||
                        (reason.GetString() != "missing" && reason.GetString() != "deleted"))
                        throw new InvalidDataException("Native absence did not prove a missing or deleted PouchDB document.");
                    continue;
                }
                response.EnsureSuccessStatusCode();
                var raw = await ReadQueryBodyAsync(response, 1024 * 1024, deadline.Token);
                bytes += raw.Length;
                if (bytes > 4 * 1024 * 1024) throw new QueryPayloadLimitException();
                using var document = JsonDocument.Parse(raw);
                ValidateUniqueProperties(document.RootElement);
                if (document.RootElement.GetProperty("_id").GetString() != id.ToString("D"))
                    throw new InvalidDataException("Native PouchDB identity differs from selected key.");
                if (!document.RootElement.TryGetProperty("_rev", out var revision) || revision.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(revision.GetString()))
                    throw new InvalidDataException("Native PouchDB revision is missing.");
                if (document.RootElement.TryGetProperty("_conflicts", out var conflicts) &&
                    (conflicts.ValueKind != JsonValueKind.Array || conflicts.GetArrayLength() != 0))
                    return Error("CQL_REVISION_AMBIGUOUS", "Resolve native PouchDB conflicts before querying.");
                if (document.RootElement.TryGetProperty("error", out _))
                    throw new InvalidDataException("Native error document cannot be a query row.");
                if (document.RootElement.TryGetProperty("_deleted", out var nativeDeleted) &&
                    (nativeDeleted.ValueKind != JsonValueKind.False))
                    throw new InvalidDataException("A native tombstone cannot be a live document response.");
                // Children are outside this bounded root projection, including embedded interface graphs.
                using var projected = new MemoryStream();
                using (var writer = new Utf8JsonWriter(projected))
                {
                    writer.WriteStartObject();
                    foreach (var property in document.RootElement.EnumerateObject())
                        if (!property.Name.Equals("Children", StringComparison.OrdinalIgnoreCase)) property.WriteTo(writer);
                    writer.WriteEndObject();
                }
                var row = NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<Holon>(System.Text.Encoding.UTF8.GetString(projected.ToArray()));
                if (row == null || row.Id != id || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("Native PouchDB holon differs from read authority.");
                if (row.IsDeleted) continue;
                row.Children = Array.Empty<IHolon>();
                rows.Add(row);
            }
            var page = rows.Skip(plan.Query.Offset).Take(plan.Query.Limit ?? rows.Count).ToArray();
            if (page.Length > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete PouchDB page exceeds result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
        }
        catch (OperationCanceledException error) when (cancellationToken.IsCancellationRequested)
        { return Error("CQL_QUERY_CANCELLED", "PouchDB query cancelled; no partial rows published.", error); }
        catch (QueryPayloadLimitException error)
        { return Error("CQL_QUERY_LIMIT", "PouchDB native payload exceeds its byte budget.", error); }
        catch (Exception error)
        { return Error("CQL_QUERY_FAILED", "Native PouchDB query failed; no partial rows published.", error); }
    }

    // One native Mango _find applies selection, deletion filtering and the window on the server.
    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan, Guid[] catalogue,
        int maximumResults, CancellationToken cancellationToken) where T : IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code, string message) => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };
        var find = CouchDBOASIS.CouchDbCqlCompiler.CompileFind(plan.Query, QueryProviderType, catalogue, camelCaseTopLevel: true);
        if (find.IsError) return Error(find.ErrorCode, find.Message);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_base}/{DbHolons}/_find")
        { Content = new StringContent(find.Result.ToJsonString(), System.Text.Encoding.UTF8, "application/json") };
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await ReadQueryBodyAsync(response, 4 * 1024 * 1024, deadline.Token));
        var admitted = new HashSet<string>(catalogue.Select(id => id.ToString("D")), StringComparer.Ordinal);
        var rows = new List<IHolon>();
        foreach (var native in document.RootElement.GetProperty("docs").EnumerateArray())
        {
            deadline.Token.ThrowIfCancellationRequested();
            ValidateUniqueProperties(native);
            if (!native.TryGetProperty("_id", out var nativeId) || nativeId.ValueKind != JsonValueKind.String || !admitted.Contains(nativeId.GetString()!))
                throw new InvalidDataException("PouchDB returned a document outside the authorized catalogue.");
            if (!native.TryGetProperty("_rev", out var revision) || revision.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(revision.GetString()))
                throw new InvalidDataException("Native PouchDB revision is missing.");
            if (native.TryGetProperty("_conflicts", out var conflicts) && (conflicts.ValueKind != JsonValueKind.Array || conflicts.GetArrayLength() != 0))
                return Error("CQL_REVISION_AMBIGUOUS", "Resolve native PouchDB conflicts before querying.");
            using var projected = new MemoryStream();
            using (var writer = new Utf8JsonWriter(projected))
            {
                writer.WriteStartObject();
                foreach (var property in native.EnumerateObject())
                    if (!property.Name.Equals("Children", StringComparison.OrdinalIgnoreCase)) property.WriteTo(writer);
                writer.WriteEndObject();
            }
            var row = NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<Holon>(System.Text.Encoding.UTF8.GetString(projected.ToArray()));
            if (row == null || row.Id.ToString("D") != nativeId.GetString() || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native PouchDB holon differs from read authority.");
            row.Children = Array.Empty<IHolon>();
            rows.Add(row);
            if (rows.Count > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete PouchDB page exceeds result budget.");
        }
        var page = rows.ToArray();
        return new(Array.AsReadOnly<IHolon>(page)) { IsLoaded = true, LoadedCount = page.Length };
    }
}
