using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Grpc.Core;
using HotChocolate;
using HotChocolate.Execution;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana;
using NextGenSoftware.OASIS.API.RestTransport;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>
    /// Who may use this node's own key, by every way in: minting is for Wizards and active paid plans; operations that
    /// can move funds or destroy tokens are for Wizards only.
    /// </summary>
    public class ServerPaidChainWriteTests
    {
        public static IEnumerable<object[]> MintRoutes => new[]
        {
            new object[] { "/api/Nft/mint-nft" },
            new object[] { "/api/Nft/mint-and-place-geo-nft" },
            new object[] { "/api/Nft/remint-nft" },
            new object[] { "/api/Nft/set-collection-size" },
            new object[] { "/api/Nft/mint-on-chain-collection-nft" },
            new object[] { "/api/Solana/Mint" },
        };

        public static IEnumerable<object[]> WizardRoutes => new[]
        {
            new object[] { "/api/v1/bridge/orders", "Bridge orders need a Wizard account." },
            new object[] { "/api/v1/bridge/orders/private", "Bridge orders need a Wizard account." },
            new object[] { "/api/Solana/Send", "Sending from this server's wallet needs a Wizard account." },
        };

        // Each caller is named by its bearer token; its plan is what the subscription service says for its avatar id.
        private static readonly Dictionary<string, Guid> Callers = new[]
            { "wizard", "free", "paid", "trialing", "cancelled", "expired", "late", "unreadable" }
            .ToDictionary(x => x, _ => Guid.NewGuid());

        private static SubscriptionRecord Plan(string planId, string status, int endsInDays = 10) =>
            new() { PlanId = planId, Status = status, CurrentPeriodEnd = DateTime.UtcNow.AddDays(endsInDays) };

        private static ISubscriptionService Subscriptions()
        {
            var plans = new Dictionary<string, SubscriptionRecord>
            {
                ["free"] = Plan("free", "active"), ["paid"] = Plan("bronze", "active"), ["trialing"] = Plan("gold", "trialing"),
                ["cancelled"] = Plan("silver", "canceled"), ["expired"] = Plan("silver", "active", -1), ["late"] = Plan("silver", "past_due"),
            };
            var service = new Mock<ISubscriptionService>(MockBehavior.Strict);
            foreach (var pair in plans)
                service.Setup(x => x.GetSubscriptionAsync(Callers[pair.Key].ToString("D"))).ReturnsAsync(pair.Value);
            service.Setup(x => x.GetSubscriptionAsync(Callers["unreadable"].ToString("D"))).ThrowsAsync(new TimeoutException("store down"));
            return service.Object;
        }

        private static NextGenSoftware.OASIS.API.DNA.OASISDNA Dna(bool paidPlansOpen) => new()
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { NFT = new NextGenSoftware.OASIS.API.DNA.NFTSettings { PaidPlanMintingEnabled = paidPlansOpen } }
        };

        private static DefaultHttpContext RequestOf(string caller)
        {
            var http = new DefaultHttpContext
            {
                RequestServices = new ServiceCollection().AddSingleton(Subscriptions()).AddSingleton(Dna(true)).BuildServiceProvider()
            };
            http.Items["Avatar"] = AvatarOf(caller);
            return http;
        }

        private static NextGenSoftware.OASIS.API.Core.Holons.Avatar AvatarOf(string caller) => new()
        {
            Id = Callers[caller], Username = caller,
            AvatarType = new EnumValue<AvatarType>(caller == "wizard" ? AvatarType.Wizard : AvatarType.User)
        };

        [Fact]
        public async Task OnlyAWizardCanSendTokensBetweenTwoChains()
        {
            var controller = new WalletController
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            controller.Avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
            {
                Id = Guid.NewGuid(), Username = "user", AvatarType = new EnumValue<AvatarType>(AvatarType.User)
            };

            var result = await controller.SendTokenAsync(new NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests.SendWeb4TokenRequest
            {
                FromProvider = new EnumValue<ProviderType>(ProviderType.SolanaOASIS),
                ToProvider = new EnumValue<ProviderType>(ProviderType.EthereumOASIS),
                Amount = 1m
            });

            Assert.True(result.IsError);
            Assert.Contains("Wizard", result.Message);
            Assert.Equal(403, controller.Response.StatusCode);
        }

        private sealed class OnlyTheseControllers : ControllerFeatureProvider
        {
            protected override bool IsController(TypeInfo type) =>
                type.AsType() == typeof(NftController) || type.AsType() == typeof(BridgeController) || type.AsType() == typeof(SolanaController) ||
                type.AsType() == typeof(EOSIOController) || type.AsType() == typeof(HolochainController);
        }

        private static string CallerOf(HttpContext context) =>
            context.Request.Headers.Authorization.ToString().Replace("Bearer ", "", StringComparison.Ordinal);

        private static async Task<(WebApplication App, HttpClient Client)> HostAsync(ISolanaService solana, bool paidPlansOpen = true)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton(solana);
            builder.Services.AddSingleton(Subscriptions());
            builder.Services.AddSingleton(Dna(paidPlansOpen));
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddRestOperationDispatcher();
            builder.Services.AddControllers().ConfigureApplicationPartManager(parts =>
            {
                foreach (var provider in parts.FeatureProviders.OfType<ControllerFeatureProvider>().ToList())
                    parts.FeatureProviders.Remove(provider);
                parts.ApplicationParts.Clear();
                parts.ApplicationParts.Add(new AssemblyPart(typeof(NftController).Assembly));
                parts.FeatureProviders.Add(new OnlyTheseControllers());
            });

            var app = builder.Build();
            app.UseRestOperationDispatcher();
            app.Use(async (context, next) =>
            {
                if (Callers.ContainsKey(CallerOf(context)))
                    context.Items["Avatar"] = AvatarOf(CallerOf(context));
                await next();
            });
            app.UseRouting();
            app.MapControllers();
            // What a generated GraphQL field or gRPC method does: run the REST route with the caller's own token.
            app.MapPost("/as-generated-operation", async (HttpContext context, RestOperationDispatcher dispatcher, string route) =>
            {
                var none = new Dictionary<string, string>();
                var result = await dispatcher.InvokeAsync(new[] { new RestRoute("POST", route) }, none, none, "{}");
                return Results.Text(result.Body, statusCode: result.Status);
            });
            await app.StartAsync();
            return (app, new HttpClient { BaseAddress = new Uri(app.Urls.First()) });
        }

        private static async Task<HttpStatusCode> PostAsync(HttpClient client, string url, string caller) =>
            (await PostForBodyAsync(client, url, caller)).Status;

        private static async Task<(HttpStatusCode Status, string Body)> PostForBodyAsync(HttpClient client, string url, string caller)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            if (caller != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", caller);
            using var response = await client.SendAsync(request);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        private static string CodeOf(string body) => System.Text.Json.JsonDocument.Parse(body).RootElement.EnumerateObject()
            .Single(x => string.Equals(x.Name, "errorCode", StringComparison.OrdinalIgnoreCase)).Value.GetString();

        private static string MessageOf(string body) => System.Text.Json.JsonDocument.Parse(body).RootElement.EnumerateObject()
            .Single(p => p.Name.Equals("message", StringComparison.OrdinalIgnoreCase)).Value.GetString();

        private static string[] BothWaysIn(string route) => new[] { route, "/as-generated-operation?route=" + Uri.EscapeDataString(route) };

        [Theory]
        [MemberData(nameof(MintRoutes))]
        public async Task MintingIsRefusedWithoutAnActivePaidPlan(string route)
        {
            var solana = new Mock<ISolanaService>(MockBehavior.Strict);
            var (app, client) = await HostAsync(solana.Object);
            await using var _ = app;

            foreach (var url in BothWaysIn(route))
            {
                foreach (var caller in new[] { "free", "trialing", "cancelled", "expired", "late" })
                {
                    var refused = await PostForBodyAsync(client, url, caller);
                    refused.Status.Should().Be(HttpStatusCode.Forbidden, $"{caller} {url}");
                    MessageOf(refused.Body).Should().Be(NftMintPlanRule.PlanRequiredMessage, $"{caller} {url}");
                }

                var unknown = await PostForBodyAsync(client, url, "unreadable");
                unknown.Status.Should().Be(HttpStatusCode.ServiceUnavailable, url);
                MessageOf(unknown.Body).Should().Be(NftMintPlanRule.PlanUnavailableMessage, url);
                CodeOf(unknown.Body).Should().Be("NFT_MINT_PLAN_UNAVAILABLE", url);
                (await PostAsync(client, url, null)).Should().Be(HttpStatusCode.Unauthorized, url);
            }
            solana.Invocations.Should().BeEmpty();
        }

        [Theory]
        [MemberData(nameof(MintRoutes))]
        public async Task WhilePaidPlanMintingIsOffOnlyWizardsGetThrough(string route)
        {
            var solana = new Mock<ISolanaService>(MockBehavior.Strict);
            var (app, client) = await HostAsync(solana.Object, paidPlansOpen: false);
            await using var _ = app;

            foreach (var url in BothWaysIn(route))
            {
                var paid = await PostForBodyAsync(client, url, "paid");
                paid.Status.Should().Be(HttpStatusCode.ServiceUnavailable, url);
                MessageOf(paid.Body).Should().Be(NFTManager.PaidMintingNotAvailableMessage, url);
                CodeOf(paid.Body).Should().Be(NFTManager.PaidMintingNotAvailableErrorCode, url);

                var free = await PostForBodyAsync(client, url, "free");
                free.Status.Should().Be(HttpStatusCode.Forbidden, url);
                MessageOf(free.Body).Should().Be(NftMintPlanRule.PlanRequiredMessage, url);
                CodeOf(free.Body).Should().Be("NFT_MINT_PLAN_REQUIRED", url);
            }
            solana.Invocations.Should().BeEmpty();
        }

        [Theory]
        [MemberData(nameof(MintRoutes))]
        public async Task AWizardOrAPaidPlanReachesTheMintRoute(string route)
        {
            var (app, client) = await HostAsync(Mock.Of<ISolanaService>());
            await using var _ = app;

            // What an empty body does next is not the point: the caller has been let through.
            foreach (var url in BothWaysIn(route))
                foreach (var caller in new[] { "wizard", "paid" })
                    (await PostAsync(client, url, caller)).Should().NotBe(HttpStatusCode.Unauthorized)
                        .And.NotBe(HttpStatusCode.Forbidden, $"{caller} {url}").And.NotBe(HttpStatusCode.ServiceUnavailable, $"{caller} {url}");
        }

        [Theory]
        [InlineData("/api/eosio/get-avatar-for-eosio-account-name?eosioAccountName=name")]
        [InlineData("/api/holochain/get-avatar-for-holochain-agentid?agentId=agent")]
        public async Task LookingAnAvatarUpByItsKeyIsForWizards(string route)
        {
            var (app, client) = await HostAsync(Mock.Of<ISolanaService>());
            await using var _ = app;

            foreach (var (caller, expected) in new[] { ("free", HttpStatusCode.Forbidden), (null, HttpStatusCode.Unauthorized) })
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, route);
                if (caller != null)
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", caller);
                using var response = await client.SendAsync(request);
                response.StatusCode.Should().Be(expected, route);
            }
        }

        [Theory]
        [InlineData("/oasis.web4.EOSIOService/GetAvatarForEOSIOAccountName")]
        [InlineData("/oasis.web4.HolochainService/GetAvatarForHolochainAgentId")]
        public void TheGrpcKeyLookupsAreNotOpenToEveryAvatar(string method) =>
            ApiSurfaceAuthorization.AvatarGrpcMethods.Should().NotContain(method);

        [Theory]
        [MemberData(nameof(WizardRoutes))]
        public async Task APaidPlanDoesNotOpenTheOperationsForWizards(string route, string refusal)
        {
            var solana = new Mock<ISolanaService>(MockBehavior.Strict);
            var (app, client) = await HostAsync(solana.Object);
            await using var _ = app;

            foreach (var url in BothWaysIn(route))
            {
                var refused = await PostForBodyAsync(client, url, "paid");
                refused.Status.Should().Be(HttpStatusCode.Forbidden, url);
                MessageOf(refused.Body).Should().Be(refusal, url);
                (await PostAsync(client, url, null)).Should().Be(HttpStatusCode.Unauthorized, url);
            }
            solana.Invocations.Should().BeEmpty();
        }

        private static NftController NftAs(string caller)
        {
            var controller = new NftController { ControllerContext = new ControllerContext { HttpContext = RequestOf(caller) } };
            controller.Avatar = AvatarOf(caller);
            return controller;
        }

        [Fact]
        public async Task APaidPlanCannotMintAsSomeoneElse()
        {
            var other = Guid.NewGuid().ToString("D");

            var geo = await NftAs("paid").MintAndPlaceGeoNFTAsync(new Models.NFT.MintAndPlaceGeoSpatialNFTRequest { MintedByAvatarId = other });
            geo.Message.Should().Be(NFTManager.MintAsAnotherAvatarMessage);

            var collection = await NftAs("paid").MintOnChainCollectionNFTAsync(new Models.NFT.MintOnChainCollectionNFTRequest { MintedByAvatarId = other });
            collection.Message.Should().Be(NFTManager.MintAsAnotherAvatarMessage);

            var mint = await NftAs("paid").MintNftAsync(new Models.NFT.MintNFTTransactionRequest
            {
                MintedByAvatarId = other, OnChainProvider = "SolanaOASIS", OffChainProvider = "MongoDBOASIS",
                NFTOffChainMetaType = "OASIS", NFTStandardType = "SPL"
            });
            mint.Message.Should().Contain("Only Wizards can supply MintedByAvatarId");
        }

        [Theory]
        [InlineData("bronze", "active", true)]
        [InlineData("enterprise", "active", true)]
        [InlineData("enterprise", "trialing", false)]
        [InlineData("free", "active", false)]
        [InlineData("silver", "past_due", false)]
        [InlineData("silver", "canceled", false)]
        [InlineData("silver", "incomplete", false)]
        [InlineData("unknown-plan", "active", false)]
        public void OnlyAPaidActiveOrTrialPlanCounts(string plan, string status, bool counts) =>
            NftMintPermission.HasActivePaidPlan(Plan(plan, status), DateTime.UtcNow).Should().Be(counts);

        [Theory]
        [InlineData(NFTManager.ChainNotOnPlanErrorCode, 403)]
        [InlineData(null, 200)]
        public void AChainRefusalFromTheManagerIsA403(string errorCode, int expected)
        {
            var result = new ObjectResult(new NextGenSoftware.OASIS.Common.OASISResult<string> { IsError = true, ErrorCode = errorCode }) { StatusCode = 200 };
            var context = new Microsoft.AspNetCore.Mvc.Filters.ResultExecutingContext(
                new ActionContext(new DefaultHttpContext(), new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor()),
                new List<Microsoft.AspNetCore.Mvc.Filters.IFilterMetadata>(), result, null);

            new NftMintAttribute().OnResultExecuting(context);

            result.StatusCode.Should().Be(expected);
        }

        public class HandWrittenFields
        {
            public string MintWeb4Nft() => "ran";
            public string SendNft() => "ran";
            public string MintSolanaNft() => "ran";
            public string SendSolanaTransaction() => "ran";
        }

        private static async Task<OperationResult> RunFieldAsync(string field, string caller)
        {
            var executor = await new ServiceCollection()
                .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = RequestOf(caller) })
                .AddGraphQL().AddQueryType<HandWrittenFields>()
                .UseField<OASISGraphQLAuthorizationMiddleware>()
                .BuildRequestExecutorAsync();
            return (OperationResult)await executor.ExecuteAsync("{ " + field + " }");
        }

        private static void FieldMustExist(string field) =>
            typeof(GraphQL.Mutation).GetMethods().Select(m => m.Name.ToLowerInvariant())
                .Should().Contain(field.ToLowerInvariant(), "the field must exist for this test to mean anything");

        [Theory]
        [InlineData("mintWeb4Nft")]
        [InlineData("mintSolanaNft")]
        public async Task HandWrittenGraphQLMintFieldsFollowTheMintRule(string field)
        {
            FieldMustExist(field);

            (await RunFieldAsync(field, "free")).Errors.Should().ContainSingle(e => e.Message == NftMintPlanRule.PlanRequiredMessage);
            (await RunFieldAsync(field, "unreadable")).Errors.Should().ContainSingle(e => e.Message == NftMintPlanRule.PlanUnavailableMessage);
            (await RunFieldAsync(field, "paid")).Errors.Should().BeNullOrEmpty();
            (await RunFieldAsync(field, "wizard")).Errors.Should().BeNullOrEmpty();
        }

        [Theory]
        [InlineData("sendNft")]
        [InlineData("sendSolanaTransaction")]
        public async Task HandWrittenGraphQLSendFieldsAreForWizards(string field)
        {
            FieldMustExist(field);

            (await RunFieldAsync(field, "paid")).Errors.Should().ContainSingle(e => e.Code == "AUTH_NOT_AUTHORIZED");
            (await RunFieldAsync(field, "wizard")).Errors.Should().BeNullOrEmpty();
        }

        private static Task<string> CallGrpc(string method, string caller) =>
            new OASISGrpcAuthorizationInterceptor().UnaryServerHandler<string, string>("request", new CallContext(method, RequestOf(caller)),
                (_, _) => Task.FromResult("ran"));

        [Theory]
        [InlineData("/oasis.web4.NftService/MintNft")]
        [InlineData("/oasis.web4.NftService/RemintNft")]
        [InlineData("/oasis.web4.SolanaService/MintSolanaNft")]
        public async Task HandWrittenGrpcMintMethodsFollowTheMintRule(string method)
        {
            Func<Task> asFree = () => CallGrpc(method, "free");
            (await asFree.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.PermissionDenied);
            Func<Task> unreadable = () => CallGrpc(method, "unreadable");
            (await unreadable.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.Unavailable);
            (await CallGrpc(method, "paid")).Should().Be("ran");
            (await CallGrpc(method, "wizard")).Should().Be("ran");
        }

        [Fact]
        public async Task HandWrittenGrpcSendIsForWizards()
        {
            Func<Task> asPaid = () => CallGrpc("/oasis.web4.NftService/SendNFT", "paid");
            (await asPaid.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.PermissionDenied);
            (await CallGrpc("/oasis.web4.NftService/SendNFT", "wizard")).Should().Be("ran");
        }

        private sealed class CallContext : ServerCallContext
        {
            private readonly Dictionary<object, object> _userState = new();
            private readonly string _method;
            public CallContext(string method, HttpContext http) { _method = method; _userState["__HttpContext"] = http; }
            protected override string MethodCore => _method;
            protected override string HostCore => "localhost";
            protected override string PeerCore => "test";
            protected override DateTime DeadlineCore => DateTime.MaxValue;
            protected override Metadata RequestHeadersCore => new Metadata();
            protected override CancellationToken CancellationTokenCore => CancellationToken.None;
            protected override Metadata ResponseTrailersCore => new Metadata();
            protected override Status StatusCore { get; set; }
            protected override WriteOptions? WriteOptionsCore { get; set; }
            protected override AuthContext AuthContextCore => new AuthContext(null, new Dictionary<string, List<AuthProperty>>());
            protected override IDictionary<object, object> UserStateCore => _userState;
            protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions options) => throw new NotSupportedException();
            protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
        }
    }
}
