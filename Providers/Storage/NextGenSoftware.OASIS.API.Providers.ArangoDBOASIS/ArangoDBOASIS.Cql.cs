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

namespace NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS;

public partial class ArangoDBOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, ICosmicQueryStorageProvider
{
    public static ArangoDBOASIS ForOwnedSandboxQueries(string password, Guid probeId)
        => new OwnedSandboxReadSource(password, probeId);

    private sealed class OwnedSandboxReadSource(string password, Guid probeId) :
        ArangoDBOASIS("http://arangodb:8529", "oasis_reader", password,
            new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 4 * 1024 * 1024 }),
        ICosmicReadOnlyQueryActivation, IDisposable
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = await GetDocAsync<Holon>(ColHolons, probeId.ToString("D")).WaitAsync(cancellationToken);
                if (row == null || row.Id != probeId || !row.IsPublic || row.IsDeleted)
                    throw new InvalidDataException("The native ArangoDB teaching record did not match its exact public identity.");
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
                    Message = "The owned ArangoDB query source could not be activated."
                };
            }
        }

        public void Dispose() => _http.Dispose();
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.ArangoDBOASIS;
    public CosmicQueryCapabilities QueryCapabilities => ArangoDbCqlCompiler.Capabilities;
    public async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(
        CosmicQueryPlan<T> plan,int maximumResults=100,CancellationToken cancellationToken=default) where T:IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code,string message,Exception cause=null)
            => new(){IsError=true,ErrorCount=1,ErrorCode=code,Message=message,Exception=cause};
        try
        {
            if(plan==null || plan.Targets.Count!=1 || plan.Targets[0].Provider!=QueryProviderType)
                return Error("CQL_PLAN_TARGET_UNAVAILABLE","One explicit ArangoDB target required.");
            if(maximumResults<1 || maximumResults>10000)
                return Error("CQL_QUERY_LIMIT","Result budget must be between1 and10,000.");
            var admission=QueryCapabilities.AdmitPlan(plan);
            if(admission.IsError)return Error(admission.ErrorCode,admission.Message);
            // The authorized catalogue comes from scope and read access; content compiles to one AQL cursor.
            var scope=CosmicQuery<T>.Create(plan.Query.Scope).WithReadAccess(plan.Query.ReadAccess);
            if(scope.IsError)return Error(scope.ErrorCode,scope.Message);
            var catalogue=ArangoDbCqlCompiler.Compile(scope.Result,QueryProviderType);
            if(catalogue.IsError)return Error(catalogue.ErrorCode,catalogue.Message);
            var content=ArangoDbCqlCompiler.CompileNative(plan.Query,QueryProviderType);
            if(content.IsError)return Error(content.ErrorCode,content.Message);
            var selected=ArangoDbCqlCompiler.Compile(plan.Query,QueryProviderType);
            if(IsVersionControlEnabled)return Error("CQL_CAPABILITY_UNSUPPORTED","Version-control mode requires a verified revision query policy.");
            cancellationToken.ThrowIfCancellationRequested();
            if(!IsProviderActivated)return Error("CQL_PROVIDER_INACTIVE","Activate configured ArangoDB before querying.");
            if(selected.IsError)return await ExecuteContentQueryAsync(plan,catalogue.Result,content.Result,maximumResults,cancellationToken);
            var rows=new List<IHolon>();long bytesRead=0;
            foreach(var id in selected.Result)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var key=id.ToString("D");
                using var request=new HttpRequestMessage(HttpMethod.Get,ApiUrl($"/_api/document/{ColHolons}/{Uri.EscapeDataString(key)}"));
                using var response=await _http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancellationToken);
                if(response.StatusCode!=HttpStatusCode.NotFound)response.EnsureSuccessStatusCode();
                using var stream=await response.Content.ReadAsStreamAsync(cancellationToken);
                using var payload=new MemoryStream();var buffer=new byte[8192];int count;
                while((count=await stream.ReadAsync(buffer,cancellationToken))!=0)
                {
                    bytesRead=checked(bytesRead+count);
                    if(bytesRead>4*1024*1024)return Error("CQL_QUERY_LIMIT","Complete native payload exceeds4MiB.");
                    payload.Write(buffer,0,count);
                }
                using var document=JsonDocument.Parse(payload.ToArray());var native=document.RootElement;
                if(response.StatusCode==HttpStatusCode.NotFound)
                {
                    if(native.TryGetProperty("errorNum",out var missing) && missing.GetInt32()==1202)continue;
                    response.EnsureSuccessStatusCode();
                }
                if(!native.TryGetProperty("_id",out var nativeId) || nativeId.GetString()!=ColHolons+"/"+key ||
                    !native.TryGetProperty("_key",out var nativeKey) || nativeKey.GetString()!=key ||
                    !native.TryGetProperty("_rev",out var revision) || revision.ValueKind!=JsonValueKind.String || string.IsNullOrWhiteSpace(revision.GetString()))
                    throw new InvalidDataException("Native ArangoDB identity/revision acknowledgement differs from selected key.");
                var row=JsonSerializer.Deserialize<Holon>(native.GetRawText(),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
                if(row==null || row.Id!=id || !plan.Query.ReadAccess.CanRead(row))throw new InvalidDataException("Native holon differs from read authority.");
                if(row.IsDeleted)continue;
                row.Children=Array.Empty<IHolon>();rows.Add(row);
            }
            // Independent native document reads; no database/federated snapshot claim.
            var page=rows.Skip(plan.Query.Offset).Take(plan.Query.Limit??rows.Count).ToArray();
            if(page.Length>maximumResults)return Error("CQL_QUERY_LIMIT","Complete page exceeds result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly<IHolon>(page)){IsLoaded=true,LoadedCount=page.Length};
        }
        catch(OperationCanceledException cause) when(cancellationToken.IsCancellationRequested)
        {return Error("CQL_QUERY_CANCELLED","ArangoDB query cancelled; no partial rows published.",cause);}
        catch(Exception cause){return Error("CQL_QUERY_FAILED","Native ArangoDB query failed; no partial rows published.",cause);}
    }

    private async Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteContentQueryAsync<T>(CosmicQueryPlan<T> plan,IReadOnlyList<Guid> catalogue,
        ArangoDbCqlCompiler.NativeSelection native,int maximumResults,CancellationToken cancellationToken) where T:IHolon
    {
        OASISResult<IReadOnlyList<IHolon>> Error(string code,string message)=>new(){IsError=true,ErrorCount=1,ErrorCode=code,Message=message};
        if(catalogue.Count==0 || plan.Query.Limit==0)return new(Array.AsReadOnly(Array.Empty<IHolon>())){IsLoaded=true};
        var bindVars=new Dictionary<string,object>(native.BindVars){
            ["@cqlCollection"]=ColHolons,["cqlKeys"]=catalogue.Select(id=>id.ToString("D")).ToArray(),
            ["cqlSkip"]=plan.Query.Offset,["cqlTake"]=plan.Query.Limit??catalogue.Count};
        var query="FOR d IN @@cqlCollection FILTER d._key IN @cqlKeys AND d.isDeleted != true AND ("+native.Filter+
            ") SORT "+native.Sort+" LIMIT @cqlSkip, @cqlTake RETURN d";
        using var request=new HttpRequestMessage(HttpMethod.Post,ApiUrl("/_api/cursor")){Content=Json(new{query,bindVars,batchSize=1000})};
        using var response=await _http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancellationToken);
        response.EnsureSuccessStatusCode();
        using var stream=await response.Content.ReadAsStreamAsync(cancellationToken);
        using var payload=new MemoryStream();var buffer=new byte[8192];int count;long bytes=0;
        while((count=await stream.ReadAsync(buffer,cancellationToken))!=0)
        {
            bytes=checked(bytes+count);
            if(bytes>4*1024*1024)return Error("CQL_QUERY_LIMIT","Complete native payload exceeds4MiB.");
            payload.Write(buffer,0,count);
        }
        using var document=JsonDocument.Parse(payload.ToArray());
        if(document.RootElement.TryGetProperty("hasMore",out var more) && more.GetBoolean())
            return Error("CQL_QUERY_LIMIT","The native cursor exceeded one bounded batch.");
        var admitted=new HashSet<Guid>(catalogue);var rows=new List<IHolon>();
        foreach(var native2 in document.RootElement.GetProperty("result").EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row=JsonSerializer.Deserialize<Holon>(native2.GetRawText(),new JsonSerializerOptions{PropertyNameCaseInsensitive=true});
            if(row==null || !admitted.Contains(row.Id) || native2.GetProperty("_key").GetString()!=row.Id.ToString("D") || row.IsDeleted || !plan.Query.ReadAccess.CanRead(row))
                throw new InvalidDataException("Native holon differs from read authority.");
            row.Children=Array.Empty<IHolon>();rows.Add(row);
            if(rows.Count>maximumResults)return Error("CQL_QUERY_LIMIT","Complete page exceeds result budget.");
        }
        var page=rows.ToArray();
        return new(Array.AsReadOnly<IHolon>(page)){IsLoaded=true,LoadedCount=page.Length};
    }
}
