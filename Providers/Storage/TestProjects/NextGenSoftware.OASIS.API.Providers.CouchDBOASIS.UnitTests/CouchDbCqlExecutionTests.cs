using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.UnitTests;

[TestClass]
public class CouchDbCqlExecutionTests
{
    // Emulates CouchDB Mango _find for identity selections: intersects every _id $in, honours IsDeleted,
    // _id order, skip and limit. Content operators are verified natively in CI.
    private sealed class Handler:HttpMessageHandler
    {
        public string Mode="valid"; public List<Guid> Reads=new(); public List<JsonObject> Finds=new();
        public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Assert.AreEqual(HttpMethod.Post,request.Method,"CQL issues one read-only Mango _find");
            Assert.IsTrue(request.RequestUri!.AbsolutePath.EndsWith("/_find"));
            var find=JsonNode.Parse(await request.Content!.ReadAsStringAsync(token))!.AsObject();Finds.Add(find);
            Assert.AreEqual(true,find["conflicts"]!.GetValue<bool>());
            if(Mode=="cancel"){Started.SetResult();await Task.Delay(Timeout.Infinite,token);}
            if(Mode=="http" || Mode=="lateHttp")return new(HttpStatusCode.ServiceUnavailable);
            IEnumerable<Guid>? selected=null;
            foreach(var condition in find["selector"]!["$and"]!.AsArray())
                if(condition!["_id"]?["$in"] is JsonArray ids)
                {
                    var set=ids.Select(id=>Guid.Parse(id!.GetValue<string>())).ToArray();
                    selected=selected==null?set:selected.Intersect(set).ToArray();
                }
            var rows=(selected??Array.Empty<Guid>()).OrderBy(id=>id.ToString("D"),StringComparer.Ordinal).ToList();
            if(Mode=="missing" || Mode=="deleted")rows.Clear(); // CouchDB filters deleted rows natively.
            rows=rows.Skip(find["skip"]!.GetValue<int>()).Take(find["limit"]!.GetValue<int>()).ToList();
            var docs=new JsonArray();
            foreach(var id in rows)
            {
                Reads.Add(id);
                var row=new Holon{Id=Mode=="wrongHolon"?Guid.NewGuid():id,Name="coffee"};
                var body=JsonNode.Parse(JsonSerializer.Serialize(row))!.AsObject();
                body["_id"]=Mode=="wrongNative"?Guid.NewGuid().ToString("D"):id.ToString("D");
                body["_rev"]=Mode=="missingRevision"?"":"1-a";
                if(Mode=="conflict")body["_conflicts"]=new JsonArray("2-other");
                if(Mode=="oversized")body["padding"]=new string('x',4*1024*1024);
                docs.Add(body);
            }
            var payload=new JsonObject{["docs"]=docs};
            return new(HttpStatusCode.OK){Content=new StringContent(Mode=="malformed"?"!":payload.ToJsonString(),Encoding.UTF8,"application/json")};
        }
    }
    private static (CouchDBOASIS P,Handler H,CosmicQuery<Holon> Q,Guid[] Ids) Setup(int count=1)
    {
        var h=new Handler();var p=new CouchDBOASIS("http://127.0.0.1:1"){IsProviderActivated=true};
        var field=typeof(CouchDBOASIS).GetField("_http",BindingFlags.NonPublic|BindingFlags.Instance)!;
        ((HttpClient)field.GetValue(p)!).Dispose();field.SetValue(p,new HttpClient(h));
        var ids=Enumerable.Range(0,count).Select(_=>Guid.NewGuid()).ToArray();
        var q=CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.CouchDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Guid.NewGuid(),ProviderType.CouchDBOASIS,ids).Result).Result;
        return(p,h,q,ids);
    }
    private static CosmicQueryPlan<Holon> Plan(CouchDBOASIS p,CosmicQuery<Holon> q)
        => CosmicQueryPlanner.Plan(q,ProviderType.CouchDBOASIS,new[]{new CosmicQueryTarget(ProviderType.CouchDBOASIS,p.QueryCapabilities)}).Result;
    [TestMethod]
    public async Task ThreeRecordCatalogueSelectsTwoNativeRows()
    {
        var(p,h,q,ids)=Setup(3);var chosen=ids.Take(2).ToArray();
        var result=await p.ExecuteCosmicQueryAsync(Plan(p,q.Where(r=>chosen.Contains(r.Id)).Result));
        Assert.IsFalse(result.IsError,result.Message);Assert.IsTrue(result.IsLoaded);Assert.AreEqual(2,result.LoadedCount);
        CollectionAssert.AreEquivalent(chosen,h.Reads.ToArray());CollectionAssert.AreEquivalent(chosen,result.Result.Select(r=>r.Id).ToArray());
        Assert.IsTrue(result.Result.All(r=>!r.Children.Any()));
    }
    [DataTestMethod][DataRow("missing")][DataRow("deleted")]
    public async Task MissingAndDeletedNativeRecordsSkip(string mode)
    {
        var(p,h,q,_)=Setup();h.Mode=mode;var result=await p.ExecuteCosmicQueryAsync(Plan(p,q));
        Assert.IsFalse(result.IsError,result.Message);Assert.AreEqual(0,result.Result.Count);
    }
    [DataTestMethod][DataRow("http")][DataRow("lateHttp")][DataRow("malformed")][DataRow("wrongNative")][DataRow("wrongHolon")][DataRow("missingRevision")]
    public async Task FailedOrMismatchedAcknowledgementReturnsNoPartialRows(string mode)
    {
        var(p,h,q,_)=Setup(2);h.Mode=mode;var result=await p.ExecuteCosmicQueryAsync(Plan(p,q));
        Assert.AreEqual("CQL_QUERY_FAILED",result.ErrorCode);Assert.IsNull(result.Result);
    }
    [TestMethod]
    public async Task ContentPredicatesCompileIntoTheFindSelector()
    {
        var(p,h,q,_)=Setup(2);
        var result=await p.ExecuteCosmicQueryAsync(Plan(p,q.Where(r=>r.Name.StartsWith("co.f",StringComparison.Ordinal) && r.Name!="tea").Result));
        Assert.IsFalse(result.IsError,result.Message);
        var selector=h.Finds.Single()["selector"]!.ToJsonString();
        StringAssert.Contains(selector,"\"$regex\":\"^co" + "\\\\" + ".f\"");
        StringAssert.Contains(selector,"\"$exists\":false");
        StringAssert.Contains(selector,"\"IsDeleted\":{\"$ne\":true}");
    }
    [TestMethod]
    public async Task ConflictingRevisionsReject()
    {
        var(p,h,q,_)=Setup();h.Mode="conflict";var result=await p.ExecuteCosmicQueryAsync(Plan(p,q));
        Assert.AreEqual("CQL_REVISION_AMBIGUOUS",result.ErrorCode);Assert.IsNull(result.Result);
    }
    [TestMethod]
    public async Task StreamBudgetEnforced()
    {
        var(p,h,q,_)=Setup();h.Mode="oversized";var result=await p.ExecuteCosmicQueryAsync(Plan(p,q));
        Assert.AreEqual("CQL_QUERY_LIMIT",result.ErrorCode);Assert.IsNull(result.Result);
    }
    [TestMethod]
    public async Task ResultBudgetEnforced()
    {
        var(p,h,q,_)=Setup(2);var result=await p.ExecuteCosmicQueryAsync(Plan(p,q),maximumResults:1);
        Assert.AreEqual("CQL_QUERY_LIMIT",result.ErrorCode);Assert.IsNull(result.Result);
    }
    [TestMethod]
    public async Task InFlightHttpCancellationPublishesNoRows()
    {
        var(p,h,q,_)=Setup();h.Mode="cancel";using var token=new CancellationTokenSource();
        var pending=p.ExecuteCosmicQueryAsync(Plan(p,q),cancellationToken:token.Token);
        await h.Started.Task;token.Cancel();var result=await pending;
        Assert.AreEqual("CQL_QUERY_CANCELLED",result.ErrorCode);Assert.IsNull(result.Result);
    }
    [TestMethod]
    public async Task UnsupportedVersionModeRejectsBeforeHttp()
    {
        var(p,h,q,_)=Setup();p.IsVersionControlEnabled=true;var result=await p.ExecuteCosmicQueryAsync(Plan(p,q));
        Assert.AreEqual("CQL_CAPABILITY_UNSUPPORTED",result.ErrorCode);Assert.AreEqual(0,h.Finds.Count);
    }
    [TestMethod]
    public async Task PagingIsAppliedNativelyInOneFind()
    {
        var(p,h,q,_)=Setup(3);var result=await p.ExecuteCosmicQueryAsync(Plan(p,q.Skip(1).Take(1).Result));
        Assert.IsFalse(result.IsError,result.Message);Assert.AreEqual(1,result.Result.Count);
        var find=h.Finds.Single();Assert.AreEqual(1,find["skip"]!.GetValue<int>());Assert.AreEqual(1,find["limit"]!.GetValue<int>());
    }
}
