using System.Reflection;
using System.Runtime.ExceptionServices;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class NativeResourceAttemptBindingTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach(var boundary in new[]{"aggregate"})
        foreach(var mode in new[]{"orphan","changed-original","unacknowledged","duplicate","provider-mismatch","incomplete","bound","ordinary"})
            yield return new object[]{boundary,mode};
    }

    [Theory][MemberData(nameof(Cases))]
    public async Task AggregationRequiresOneOriginalAdmittedAttempt(string boundary,string mode)
    {
        var receipt=new UsageProviderReceipt{Provider="AWSOASIS",ClientRequestId="route-original",ProviderRequestId="request-original",
            Units=1,ActualCostUsd=0.25m,CostSource="controlled-service-tariff",PricingCatalogueVersion="controlled-v1"};
        if(mode!="ordinary")receipt.NativeResourceUsage=new(){new("AWSOASIS","request-original","sdk-request-original",
            "eu-west-1/table/OasisHolons","read-capacity-units","Total",mode=="incomplete"?null:0.5m,DateTime.UtcNow)};
        var operation=new UsageOutboxOperation{Id=Guid.NewGuid().ToString("D"),UserId=Guid.NewGuid().ToString("D"),
            Service="resource-binding-tests",ExecutionOwner="owner-original",State="executing",
            Policy=new UsageEndpointPolicy{RequiresProviderMeasurement=false},Receipts=new(){receipt}};
        if(mode is not ("orphan" or "ordinary")){
            var attempt=new UsageProviderAttempt{Provider=mode=="provider-mismatch"?"other-provider":"AWSOASIS",
                ClientRequestId="route-original",ProviderRequestId=mode=="changed-original"?"different-request":mode=="unacknowledged"?null:"request-original",
                StartedAtUtc=DateTime.UtcNow};
            operation.ProviderAttempts.Add(attempt);
            if(mode=="duplicate")operation.ProviderAttempts.Add(attempt);
        }
        async Task Invoke()
        {
            var method=typeof(UsageProviderReceipt).Assembly.GetType("NextGenSoftware.OASIS.API.Core.Services.Subscriptions.UsageCanonical")!.GetMethod("Aggregate")!;
            try{method.Invoke(null,new object[]{operation,"succeeded"});}
            catch(TargetInvocationException failure) when(failure.InnerException!=null){ExceptionDispatchInfo.Capture(failure.InnerException).Throw();}
            await Task.CompletedTask;
        }
        if(mode is "bound" or "ordinary"){
            await Invoke();
        }else{
            await Assert.ThrowsAsync<UsageProtocolException>(Invoke);
        }
    }
}
