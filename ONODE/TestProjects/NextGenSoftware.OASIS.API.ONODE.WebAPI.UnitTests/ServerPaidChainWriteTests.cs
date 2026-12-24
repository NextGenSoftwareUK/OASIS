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
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana;
using NextGenSoftware.OASIS.API.RestTransport;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>Operations this node's own key pays for are for Wizard avatars only, by every way in.</summary>
    public class ServerPaidChainWriteTests
    {
        public static IEnumerable<object[]> Routes => new[]
        {
            new object[] { "/api/Nft/mint-and-place-geo-nft" },
            new object[] { "/api/Nft/remint-nft" },
            new object[] { "/api/Nft/set-collection-size" },
            new object[] { "/api/v1/bridge/orders" },
            new object[] { "/api/v1/bridge/orders/private" },
            new object[] { "/api/Nft/mint-on-chain-collection-nft" },
            new object[] { "/api/Solana/Mint" },
            new object[] { "/api/Solana/Send" },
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

        private static AvatarType? CallerOf(HttpContext context) => context.Request.Headers.Authorization.ToString() switch
        {
            "Bearer wizard" => AvatarType.Wizard,
            "Bearer user" => AvatarType.User,
            _ => null
        };

        private static async Task<(WebApplication App, HttpClient Client)> HostAsync(ISolanaService solana)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton(solana);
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
                if (CallerOf(context) is AvatarType type)
                    context.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(type) };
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

        [Theory]
        [MemberData(nameof(Routes))]
        public async Task OnlyAWizardGetsPastTheRoute(string route)
        {
            var solana = new Mock<ISolanaService>(MockBehavior.Strict);
            var (app, client) = await HostAsync(solana.Object);
            await using var _ = app;

            foreach (var url in new[] { route, "/as-generated-operation?route=" + Uri.EscapeDataString(route) })
            {
                var refused = await PostForBodyAsync(client, url, "user");
                refused.Status.Should().Be(HttpStatusCode.Forbidden, url);
                refused.Body.Should().Contain("Wizard account", url);
                (await PostAsync(client, url, null)).Should().Be(HttpStatusCode.Unauthorized, url);
            }
            solana.Invocations.Should().BeEmpty();
        }

        [Theory]
        [InlineData("/api/Nft/mint-and-place-geo-nft")]
        [InlineData("/api/Nft/remint-nft")]
        [InlineData("/api/Nft/mint-on-chain-collection-nft")]
        public async Task AWizardStillReachesTheRoute(string route)
        {
            var (app, client) = await HostAsync(Mock.Of<ISolanaService>());
            await using var _ = app;

            // What an empty body does next is not the point: the caller has been let through.
            foreach (var url in new[] { route, "/as-generated-operation?route=" + Uri.EscapeDataString(route) })
                (await PostAsync(client, url, "wizard")).Should().NotBe(HttpStatusCode.Unauthorized).And.NotBe(HttpStatusCode.Forbidden, url);
        }

        [Theory]
        [InlineData("/api/eosio/get-avatar-for-eosio-account-name?eosioAccountName=name")]
        [InlineData("/api/holochain/get-avatar-for-holochain-agentid?agentId=agent")]
        public async Task LookingAnAvatarUpByItsKeyIsForWizards(string route)
        {
            var (app, client) = await HostAsync(Mock.Of<ISolanaService>());
            await using var _ = app;

            foreach (var (caller, expected) in new[] { ("user", HttpStatusCode.Forbidden), (null, HttpStatusCode.Unauthorized) })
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

        public class HandWrittenFields
        {
            public string MintWeb4Nft() => "ran";
            public string SendNft() => "ran";
            public string MintSolanaNft() => "ran";
            public string SendSolanaTransaction() => "ran";
        }

        [Theory]
        [InlineData("mintWeb4Nft")]
        [InlineData("sendNft")]
        [InlineData("mintSolanaNft")]
        [InlineData("sendSolanaTransaction")]
        public async Task HandWrittenGraphQLFieldsAreForWizards(string field)
        {
            typeof(GraphQL.Mutation).GetMethods().Select(m => m.Name.ToLowerInvariant())
                .Should().Contain(field.ToLowerInvariant(), "the field must exist for this test to mean anything");

            async Task<OperationResult> RunAsync(AvatarType type)
            {
                var http = new DefaultHttpContext();
                http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { AvatarType = new EnumValue<AvatarType>(type) };
                var executor = await new ServiceCollection()
                    .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = http })
                    .AddGraphQL().AddQueryType<HandWrittenFields>()
                    .UseField<OASISGraphQLAuthorizationMiddleware>()
                    .BuildRequestExecutorAsync();
                return (OperationResult)await executor.ExecuteAsync("{ " + field + " }");
            }

            var refusal = (await RunAsync(AvatarType.User)).Errors.Should().ContainSingle(e => e.Code == "AUTH_NOT_AUTHORIZED").Subject;
            if (field.Contains("mint", StringComparison.OrdinalIgnoreCase))
                refusal.Message.Should().Contain("Minting needs a Wizard account.");
            (await RunAsync(AvatarType.Wizard)).Errors.Should().BeNullOrEmpty();
        }

        [Theory]
        [InlineData("/oasis.web4.NftService/MintNft")]
        [InlineData("/oasis.web4.NftService/RemintNft")]
        [InlineData("/oasis.web4.NftService/SendNFT")]
        [InlineData("/oasis.web4.SolanaService/MintSolanaNft")]
        public async Task HandWrittenGrpcMethodsAreForWizards(string method)
        {
            var interceptor = new OASISGrpcAuthorizationInterceptor();
            var ran = 0;

            Task<string> CallAs(AvatarType type)
            {
                var http = new DefaultHttpContext();
                http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { AvatarType = new EnumValue<AvatarType>(type) };
                return interceptor.UnaryServerHandler<string, string>("request", new CallContext(method, http),
                    (_, _) => { ran++; return Task.FromResult("ran"); });
            }

            Func<Task> asUser = () => CallAs(AvatarType.User);
            (await asUser.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.PermissionDenied);
            ran.Should().Be(0);
            (await CallAs(AvatarType.Wizard)).Should().Be("ran");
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
