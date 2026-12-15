using System.Reflection;
using System.Runtime.ExceptionServices;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// Resource evidence binding on the real holon outbox store, backed by a real SQLite file (a real shipping provider with
/// native conditional units of work and queries; no mocks).
/// </summary>
public sealed class NativeResourceAttemptBindingTests : IAsyncLifetime
{
    private string _file;
    private SQLLiteDBOASIS _provider;
    private HolonUsageOutboxStore _store;

    public async Task InitializeAsync()
    {
        _file=Path.Combine(Path.GetTempPath(),"oasis-outbox-binding-"+Guid.NewGuid().ToString("N")+".db");
        _provider=new SQLLiteDBOASIS("Data Source="+_file);
        var activated=await _provider.ActivateProviderAsync();
        Assert.False(activated.IsError,activated.Message);
        _store=new HolonUsageOutboxStore(_provider,"WEB6");
        await _store.InitializeAsync(default);
    }

    public Task DisposeAsync()
    {
        _provider.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach(var path in new[]{_file,_file+"-wal",_file+"-shm",_file+"-journal"})if(File.Exists(path))File.Delete(path);
        return Task.CompletedTask;
    }

    private async Task<UsageOutboxOperation> BeginAsync(UsageOutboxOperation operation)
    {
        Assert.True(await _store.TryBeginAsync(operation,default));
        return await _store.GetAsync(operation.Id,default);
    }

    [Theory]
    [InlineData("receipt")]
    [InlineData("outer-list")]
    [InlineData("resource-list")]
    public async Task SettlementRetainsValidatedEvidenceAgainstCallerMutationDuringPersistence(string mutation)
    {
        var receipt=new UsageProviderReceipt{Provider="AWSOASIS",ClientRequestId="route-original",ProviderRequestId="request-original",
            NativeResourceUsage=new(){new("AWSOASIS","request-original","sdk-request-original","table-original",
                "read-capacity-units","Total",0.5m,DateTime.UtcNow)}};
        var settlement=new UsageSettlementRequest{Outcome="succeeded",ProviderReceipts=new(){receipt}};
        var operation=new UsageOutboxOperation{Id=Guid.NewGuid().ToString("D"),UserId=Guid.NewGuid().ToString("D"),Service="WEB6",ExecutionOwner="owner",State="executing"};
        operation.ProviderAttempts.Add(new(){Provider="AWSOASIS",ClientRequestId="route-original",ProviderRequestId="request-original"});
        await BeginAsync(operation);
        // The caller keeps running while persistence is in flight: the store must have captured the validated evidence already.
        var persistence=_store.EnqueueAsync(operation.Id,"owner",settlement,0,default);
        if(mutation=="receipt")receipt.ProviderRequestId="caller-replacement";
        else if(mutation=="outer-list")settlement.ProviderReceipts.Clear();
        else receipt.NativeResourceUsage.Clear();
        await persistence;
        var saved=Assert.Single((await _store.GetAsync(operation.Id,default)).Settlement.ProviderReceipts);
        Assert.Equal("request-original",saved.ProviderRequestId);
        var resource=Assert.Single(saved.NativeResourceUsage);
        Assert.Equal("sdk-request-original",resource.NativeRequestId);
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach(var boundary in new[]{"aggregate","append","enqueue"})
        foreach(var mode in new[]{"orphan","changed-original","unacknowledged","duplicate","provider-mismatch","incomplete","bound","ordinary"})
            yield return new object[]{boundary,mode};
    }

    [Theory][MemberData(nameof(Cases))]
    public async Task ResourceEvidenceRequiresOneOriginalAdmittedAttemptAtEveryBoundary(string boundary,string mode)
    {
        var receipt=new UsageProviderReceipt{Provider="AWSOASIS",ClientRequestId="route-original",ProviderRequestId="request-original",
            Units=1,ActualCostUsd=0.25m,CostSource="controlled-service-tariff",PricingCatalogueVersion="controlled-v1"};
        if(mode!="ordinary")receipt.NativeResourceUsage=new(){new("AWSOASIS","request-original","sdk-request-original",
            "eu-west-1/table/OasisHolons","read-capacity-units","Total",mode=="incomplete"?null:0.5m,DateTime.UtcNow)};
        var operation=new UsageOutboxOperation{Id=Guid.NewGuid().ToString("D"),UserId=Guid.NewGuid().ToString("D"),
            Service="WEB6",ExecutionOwner="owner-original",State="executing",
            Policy=new UsageEndpointPolicy{RequiresProviderMeasurement=false},Receipts=new(){receipt}};
        if(mode is not ("orphan" or "ordinary")){
            var attempt=new UsageProviderAttempt{Provider=mode=="provider-mismatch"?"other-provider":"AWSOASIS",
                ClientRequestId="route-original",ProviderRequestId=mode=="changed-original"?"different-request":mode=="unacknowledged"?null:"request-original",
                StartedAtUtc=DateTime.UtcNow};
            operation.ProviderAttempts.Add(attempt);
            if(mode=="duplicate")operation.ProviderAttempts.Add(attempt);
        }
        // Append proves its own evidence, so the receipt must not already be durable for that boundary.
        if(boundary=="append")operation.Receipts.Clear();
        var stored=await BeginAsync(operation);
        var before=stored.EvidenceRevision;
        var beforeReceipts=stored.Receipts.Count;
        async Task Invoke()
        {
            if(boundary=="aggregate"){
                var method=typeof(UsageProviderReceipt).Assembly.GetType("NextGenSoftware.OASIS.API.Core.Services.Subscriptions.UsageCanonical")!.GetMethod("Aggregate")!;
                try{method.Invoke(null,new object[]{operation,"succeeded"});}
                catch(TargetInvocationException failure) when(failure.InnerException!=null){ExceptionDispatchInfo.Capture(failure.InnerException).Throw();}
            }else if(boundary=="append"){
                await _store.AppendReceiptAsync(operation.Id,operation.ExecutionOwner,receipt,default);
            }else{
                var settlement=new UsageSettlementRequest{OperationId=operation.Id,UserId=operation.UserId,ConsumingService=operation.Service,
                    Outcome="succeeded",ActualCostUsd=receipt.ActualCostUsd,Units=receipt.Units,Provider=receipt.Provider,
                    ProviderRequestId=receipt.ProviderRequestId,ProviderReceipts=new(){receipt}};
                await _store.EnqueueAsync(operation.Id,operation.ExecutionOwner,settlement,before,default);
            }
        }
        var after=default(UsageOutboxOperation);
        if(mode is "bound" or "ordinary"){
            await Invoke();
            after=await _store.GetAsync(operation.Id,default);
            if(boundary=="aggregate")Assert.Equal(before,after.EvidenceRevision);
            else Assert.True(after.EvidenceRevision>before||after.Settlement!=null);
        }else{
            await Assert.ThrowsAsync<UsageProtocolException>(Invoke);
            after=await _store.GetAsync(operation.Id,default);
            // A rejected boundary must write nothing.
            Assert.Equal(before,after.EvidenceRevision);
            Assert.Equal(beforeReceipts,after.Receipts.Count);
            Assert.Null(after.Settlement);
        }
    }
}
