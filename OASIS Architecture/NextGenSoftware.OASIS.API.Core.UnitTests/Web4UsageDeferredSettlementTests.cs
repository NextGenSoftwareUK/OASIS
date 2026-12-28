using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class Web4UsageDeferredSettlementTests
{
    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task AnUnacknowledgedSettlementStillReturnsTheResultOfTheWorkDone(HttpStatusCode refusal)
    {
        var user = Guid.NewGuid().ToString("D");
        var options = new Web4UsageLedgerOptions { Service = "WEB5", EndpointPolicy = _ => new UsageEndpointPolicy {
            MeterCategory = "api.request", ReservedUnits = 1, PricingCatalogueVersion = "test-v1", RequiresProviderMeasurement = false } };
        var authority = new Mock<IUsageReservationAuthority>();
        authority.Setup(a => a.AuthorizeUsageAsync(It.IsAny<string>(), It.IsAny<UsageAuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, UsageAuthorizationRequest request, CancellationToken _) => new SubscriptionAuthorizationResult {
                Allowed = true, UserId = user, OperationId = request.OperationId, Status = "authorized", ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5) });
        authority.Setup(a => a.StartUsageAsync(It.IsAny<UsageStartRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UsageStartRequest request, CancellationToken _) => new UsageStartResult { Started = true, OperationId = request.OperationId });
        authority.Setup(a => a.SettleUsageAsync(It.IsAny<UsageSettlementRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("controlled", null, refusal));
        UsageOutboxOperation operation = null!;
        var outbox = new Mock<IUsageOutboxStore>();
        outbox.Setup(o => o.TryBeginAsync(It.IsAny<UsageOutboxOperation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UsageOutboxOperation value, CancellationToken _) => { operation = value; return true; });
        outbox.Setup(o => o.RecordObservedOutcomeAsync(It.IsAny<string>(), It.IsAny<string>(), "succeeded", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => operation);
        outbox.Setup(o => o.EnqueueAndClaimAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<UsageSettlementRequest>(), It.IsAny<long>(),
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string _, UsageSettlementRequest settlement, long _, string _, DateTime _, TimeSpan _, CancellationToken _) =>
                { operation.Settlement = settlement; operation.State = "pending"; return operation; });

        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/api/work";
        context.Request.Headers.Authorization = "Bearer test";
        context.Request.Headers["Idempotency-Key"] = "deferred-settlement";
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user) }, "test"));
        context.Response.Body = new MemoryStream();
        var middleware = new Web4UsageLedgerMiddleware(http => http.Response.WriteAsync("work done"), NullLogger<Web4UsageLedgerMiddleware>.Instance);

        await middleware.InvokeAsync(context, new Web4UsageExecution(authority.Object, outbox.Object, options), options);

        Assert.Equal(200, context.Response.StatusCode);
        Assert.Equal("pending", context.Response.Headers["X-OASIS-Usage-Settlement"].ToString());
        context.Response.Body.Position = 0;
        Assert.Equal("work done", await new StreamReader(context.Response.Body).ReadToEndAsync());
        outbox.Verify(o => o.RetryAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<string>(),
            refusal == HttpStatusCode.Forbidden, It.IsAny<CancellationToken>()), Times.Once);
    }
}
