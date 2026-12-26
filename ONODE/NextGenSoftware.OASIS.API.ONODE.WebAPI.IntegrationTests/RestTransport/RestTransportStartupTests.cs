using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using NextGenSoftware.OASIS.API.RestTransport.Web4.Protos;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Subscription;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.RestTransport
{
    /// <summary>These tests switch the process-wide OASIS_REST_TRANSPORT variable on, so nothing else may run beside them.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class RestTransportStartupCollection
    {
        public const string Name = "WEB4 REST transport startup";
    }

    /// <summary>The shipping WEB4 startup with the generated gRPC/GraphQL transport switched on.</summary>
    [Collection(RestTransportStartupCollection.Name)]
    public sealed class RestTransportStartupTests
    {
        [Fact]
        public async Task ShippingStartupServesAGeneratedFieldAsItsRestRoute()
        {
            var previous = Environment.GetEnvironmentVariable("OASIS_REST_TRANSPORT");
            Environment.SetEnvironmentVariable("OASIS_REST_TRANSPORT", "true");
            try
            {
                using var factory = new SubscriptionWebAppFactory();
                var client = factory.CreateClient();
                client.DefaultRequestHeaders.Add(TestAuthenticationHandler.HeaderName, "true");

                var response = await client.GetAsync("/graphql?sdl");
                var schema = await response.Content.ReadAsStringAsync();

                response.StatusCode.Should().Be(HttpStatusCode.OK, schema);
                schema.Should().Contain("type RestOperationResult");

                // The shipping rule that GraphQL is for Wizard avatars covers the generated fields.
                var refused = await client.PostAsJsonAsync("/graphql", new { query = "query { subscriptionGetPlans { status body } }" });
                (await refused.Content.ReadAsStringAsync()).Should().Contain("AUTH_NOT_AUTHORIZED");

                // A generated field runs the real REST route of the shipping pipeline.
                // Both headers travel with the operation: the test identity and, as X-OASIS-*, the Wizard marker.
                client.DefaultRequestHeaders.Add(TestAuthenticationHandler.WizardHeaderName, "true");
                var call = await client.PostAsJsonAsync("/graphql", new { query = "query { subscriptionGetPlans { status body } }" });
                var text = await call.Content.ReadAsStringAsync();
                var rest = await client.GetAsync("/api/subscription/plans");
                text.Should().NotContain("\"errors\"");
                var field = JsonDocument.Parse(text).RootElement.GetProperty("data").GetProperty("subscriptionGetPlans");
                field.GetProperty("status").GetInt32().Should().Be((int)rest.StatusCode, text);
                field.GetProperty("body").GetString().Should().Be(await rest.Content.ReadAsStringAsync());

                // So does a generated rpc (GetPlans has a hand-written one, so use an operation that does not).
                var prices = await client.GetAsync("/api/Subscription/overages/prices");
                using var channel = GrpcChannel.ForAddress(factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = factory.Server.CreateHandler() });
                var method = new Method<RestRequest, RestResponse>(MethodType.Unary, "oasis.web4.rest.RestSubscriptionService", "GetPaidOveragePrices",
                    Marshallers.Create(m => m.ToByteArray(), RestRequest.Parser.ParseFrom),
                    Marshallers.Create(m => m.ToByteArray(), RestResponse.Parser.ParseFrom));
                var identity = new Metadata
                {
                    { TestAuthenticationHandler.HeaderName.ToLowerInvariant(), "true" },
                    { TestAuthenticationHandler.WizardHeaderName.ToLowerInvariant(), "true" }
                };
                var rpc = await channel.CreateCallInvoker().AsyncUnaryCall(method, null, new CallOptions(identity), new RestRequest()).ResponseAsync;
                rpc.Status.Should().Be((int)prices.StatusCode, rpc.Body);
                rpc.Body.Should().Be(await prices.Content.ReadAsStringAsync());
            }
            finally
            {
                Environment.SetEnvironmentVariable("OASIS_REST_TRANSPORT", previous);
            }
        }
    }
}
