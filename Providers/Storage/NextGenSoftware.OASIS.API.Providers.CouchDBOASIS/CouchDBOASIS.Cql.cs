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

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS;

public partial class CouchDBOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public ProviderType QueryProviderType => Core.Enums.ProviderType.CouchDBOASIS;
    protected virtual bool UsesExactReadTransport => false;

    public CosmicQueryCapabilities QueryCapabilities => UsesExactReadTransport
        ? BoundedIdentityCqlCompiler.Capabilities
        : CouchDbCqlCompiler.Capabilities;
    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code,string message,Exception cause=null)
            => new(){IsError=true,ErrorCount=1,ErrorCode=code,Message=message,Exception=cause};
        try
        {
            if(plan==null || plan.Targets.Count!=1 || plan.Targets[0].Provider!=QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE","One explicit CouchDB target required.");
            if(maximumResults<1 || maximumResults>10000)
                return Error("CQL_QUERY_LIMIT","Result budget must be between1 and10,000.");
            var admission=QueryCapabilities.AdmitPlan(plan);
            if(admission.IsError)return Error(admission.ErrorCode,admission.Message);
            if(IsVersionControlEnabled)return Error("CQL_CAPABILITY_UNSUPPORTED","Version-control mode requires a verified revision query policy.");
            cancellationToken.ThrowIfCancellationRequested();
            if(!IsProviderActivated)return Error("CQL_PROVIDER_INACTIVE","Activate configured CouchDB before querying.");
            if (UsesExactReadTransport)
            {
                var keys = CouchDbCqlCompiler.Compile(plan.Query, QueryProviderType);
                if (keys.IsError) return Error(keys.ErrorCode, keys.Message);
                var exactPage = await ReadExactCqlPageAsync(plan.Query, keys.Result, cancellationToken);
                if (exactPage.Length > maximumResults)
                    return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
                cancellationToken.ThrowIfCancellationRequested();
                return new(Array.AsReadOnly(exactPage)) { IsLoaded = true, LoadedCount = exactPage.Length };
            }

            // The authorized catalogue comes from scope and read access only; content predicates compile to Mango.
            var source=CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if(source.IsError)return Error(source.ErrorCode,source.Message);
            var shape=CouchDbCqlCompiler.CompileFind(plan.Query,QueryProviderType,Array.Empty<Guid>());
            if(shape.IsError)return Error(shape.ErrorCode,shape.Message);
            var selected=CouchDbCqlCompiler.Compile(source.Result,QueryProviderType);
            if(selected.IsError)return Error(selected.ErrorCode,selected.Message);
            var catalogue = selected.Result.Where(id => plan.Query.ReadAccess.CanRead(id, false, Guid.Empty)).ToArray();
            var find = CouchDbCqlCompiler.CompileFind(plan.Query, QueryProviderType, catalogue);
            if (find.IsError) return Error(find.ErrorCode, find.Message);
            // One native Mango _find applies selection, deletion filtering and the window in CouchDB.
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/{DbHolons}/_find")
            { Content = new StringContent(find.Result.ToJsonString(), System.Text.Encoding.UTF8, "application/json") };
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // CouchDB error/reason describe the rejected request shape; they carry no record data.
                string reason = null;
                try
                {
                    using var failure = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                    reason = (failure.RootElement.TryGetProperty("error", out var e) ? e.GetString() : null) + ": " +
                        (failure.RootElement.TryGetProperty("reason", out var r) ? r.GetString() : null);
                }
                catch (JsonException) { reason = "unreadable error body"; }
                throw new HttpRequestException("CouchDB _find returned " + (int)response.StatusCode + " (" + reason + ").");
            }
            var budget = new CqlPayloadBudget();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var payload = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = await stream.ReadAsync(buffer, cancellationToken)) != 0) { budget.Consume(count); payload.Write(buffer, 0, count); }
            using var document = JsonDocument.Parse(payload.ToArray());
            var rows = new List<IHolon>();
            var admitted = new HashSet<string>(catalogue.Select(id => id.ToString("D")), StringComparer.Ordinal);
            foreach (var native in document.RootElement.GetProperty("docs").EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!native.TryGetProperty("_id", out var nativeId) || nativeId.ValueKind != JsonValueKind.String || !admitted.Contains(nativeId.GetString()))
                    throw new InvalidDataException("CouchDB returned a document outside the authorized catalogue.");
                if (!native.TryGetProperty("_rev", out var revision) || revision.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(revision.GetString()))
                    throw new InvalidDataException("Native CouchDB revision is missing.");
                if (native.TryGetProperty("_conflicts", out var conflicts) && (conflicts.ValueKind != JsonValueKind.Array || conflicts.GetArrayLength() != 0))
                    throw new CqlRevisionConflictException();
                var row = NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<Holon>(native.GetRawText());
                if (row == null || row.Id.ToString("D") != nativeId.GetString() || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                    throw new InvalidDataException("Native holon differs from read authority.");
                row.Children = Array.Empty<IHolon>(); rows.Add(row);
            }
            var page = rows.ToArray();
            if (page.Length > maximumResults) return Error("CQL_QUERY_LIMIT", "Complete page exceeds result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)){IsLoaded=true,LoadedCount=page.Length};
        }
        catch (CqlPayloadLimitException cause)
        { return Error("CQL_QUERY_LIMIT", "Complete native payload exceeds 4 MiB.", cause); }
        catch (CqlRevisionConflictException cause)
        { return Error("CQL_REVISION_AMBIGUOUS", "Resolve native CouchDB conflicts before selecting records.", cause); }
        catch(OperationCanceledException cause) when(cancellationToken.IsCancellationRequested)
        {return Error("CQL_QUERY_CANCELLED","CouchDB query cancelled; no partial rows published.",cause);}
        catch(Exception cause){return Error("CQL_QUERY_FAILED","Native CouchDB query failed; no partial rows published.",cause);}
    }

    private async Task<IHolon[]> ReadExactCqlPageAsync<T>(
        CosmicQuery<T> query, IReadOnlyList<Guid> keys, CancellationToken cancellationToken) where T : IHolon
    {
        var rows = new List<IHolon>();
        var budget = new CqlPayloadBudget();
        foreach (var id in keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!query.ReadAccess.CanRead(id, false, Guid.Empty))
                continue;
            var row = await ReadCqlHolonAsync(id, budget, cancellationToken);
            if (row == null)
                continue;
            if (!query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native holon differs from read authority.");
            if (row.IsDeleted)
                continue;
            row.Children = Array.Empty<IHolon>();
            rows.Add(row);
        }

        return rows.Skip(query.Offset).Take(query.Limit ?? rows.Count).ToArray();
    }

    protected async Task<OASISResult<bool>> VerifyPublicQueryProbeAsync(Guid id, CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = await ReadCqlHolonAsync(id, new CqlPayloadBudget(), cancellationToken);
            if (row == null || row.IsDeleted || !row.IsPublic)
                throw new InvalidDataException("CouchDB did not return the configured public teaching record.");

            cancellationToken.ThrowIfCancellationRequested();
            IsProviderActivated = true;
            return new(true);
        }
        catch (Exception cause)
        {
            return new()
            {
                IsError = true,
                ErrorCount = 1,
                ErrorCode = cause is OperationCanceledException && cancellationToken.IsCancellationRequested
                    ? "CQL_QUERY_CANCELLED" : "CQL_QUERY_SOURCE_UNAVAILABLE",
                Message = "CouchDB could not verify its public teaching record.",
                Exception = cause
            };
        }
    }

    private async Task<Holon> ReadCqlHolonAsync(Guid id, CqlPayloadBudget budget, CancellationToken cancellationToken)
    {
        var key = id.ToString("D");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{_baseUrl}/{DbHolons}/{Uri.EscapeDataString(key)}?conflicts=true");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var payload = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(buffer, cancellationToken)) != 0)
        {
            budget.Consume(count);
            payload.Write(buffer, 0, count);
        }

        using var document = JsonDocument.Parse(payload.ToArray());
        var native = document.RootElement;
        if (!native.TryGetProperty("_id", out var nativeId) || nativeId.GetString() != key ||
            !native.TryGetProperty("_rev", out var revision) || revision.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(revision.GetString()))
            throw new InvalidDataException("Native CouchDB identity or revision differs from the selected key.");
        if (native.TryGetProperty("_conflicts", out var conflicts) &&
            (conflicts.ValueKind != JsonValueKind.Array || conflicts.GetArrayLength() != 0))
            throw new CqlRevisionConflictException();

        var row = NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<Holon>(native.GetRawText());
        if (row == null || row.Id != id)
            throw new InvalidDataException("Native holon differs from the selected key.");
        return row;
    }

    private sealed class CqlPayloadBudget
    {
        private int bytesRead;
        public void Consume(int count)
        {
            bytesRead = checked(bytesRead + count);
            if (bytesRead > 4 * 1024 * 1024) throw new CqlPayloadLimitException();
        }
    }

    private sealed class CqlPayloadLimitException : Exception { }
    private sealed class CqlRevisionConflictException : Exception { }
}
