using System.IO;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using HotChocolate.Language;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class GraphQlPlacesCatalogueOperationTests
{
    [Theory]
    [InlineData("{\"query\":\"{ placesNearby { json } }\"}", true)]
    [InlineData("{\"query\":\"{ placesNearby { json } placesVisits { json } }\"}", false)]
    [InlineData("{\"id\":\"stored\",\"query\":\"{ placesNearby { json } }\"}", false)]
    [InlineData("{\"query\":\"{ placesNearby { json } }\",\"extensions\":{}}", false)]
    [InlineData("[{\"query\":\"{ placesNearby { json } }\"}]", false)]
    public async Task Uses_the_shipping_HTTP_parser_without_changing_request_body(string json, bool catalogueOnly)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddGraphQLServer().AddQueryType<ParserQuery>();
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var request = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(authenticationType: "test"))
        };
        var bytes = Encoding.UTF8.GetBytes(json);
        await using var body = new MemoryStream(bytes);
        request.Request.Body = body;
        request.Request.ContentLength = bytes.Length;
        request.Request.ContentType = "application/json";
        request.Request.Method = "POST";
        request.Request.Path = "/graphql";

        var configured = new UsageEndpointPolicy { RequiresProviderMeasurement = true, MeterCategory = "api.request" };
        var middleware = new GraphQlPlacesUsageAdmission(context =>
        {
            Assert.Equal(0, context.Request.Body.Position);
            Assert.Equal(!catalogueOnly, GraphQlPlacesUsageAdmission.RequiresPreparedStorage(context));
            var selected = GraphQlPlacesUsageAdmission.SelectUsagePolicy(context, configured);
            Assert.Equal(!catalogueOnly, selected!.RequiresProviderMeasurement);
            Assert.Equal(configured.MeterCategory, selected.MeterCategory);
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(request);
        Assert.True(configured.RequiresProviderMeasurement);
    }

    public sealed class ParserQuery
    {
        public string Ping() => "pong";
    }

    [Fact]
    public void A_request_batch_cannot_select_catalogue_only_accounting()
    {
        using var request = new GraphQLRequest(Utf8GraphQLParser.Parse("{ placesNearby { json } }"),
            null, null, null, null, null, null, true);
        Assert.True(GraphQlPlacesCatalogueOperation.IsCatalogueOnly(new[] { request }));
        Assert.False(GraphQlPlacesCatalogueOperation.IsCatalogueOnly(new[] { request, request }));
        Assert.False(GraphQlPlacesCatalogueOperation.IsCatalogueOnly(System.Array.Empty<GraphQLRequest>()));
    }

    [Theory]
    [InlineData("{ placesNearby { json } }", null, true)]
    [InlineData("query Look { near: placesNearby { json } }", "Look", true)]
    [InlineData("query A { ...F } fragment F on Query { ... on Query { placesNearby { json } } }", "A", true)]
    [InlineData("query A { placesNearby { json } } query B { placesVisits { json } }", "A", true)]
    [InlineData("query A { placesNearby { json } } query B { placesVisits { json } }", "B", false)]
    [InlineData("query A { placesNearby { json } } query B { placesVisits { json } }", null, false)]
    [InlineData("{ placesNearby { json } ...F } fragment F on Query { placesVisits { json } }", null, false)]
    [InlineData("{ placesNearby: placesVisits { json } }", null, false)]
    [InlineData("mutation { observePlace { json } }", null, false)]
    [InlineData("{ placesNearby { json } ...Missing }", null, false)]
    public void Classifies_selected_root_fields(string query, string? operationName, bool expected)
    {
        Assert.Equal(expected,
            GraphQlPlacesCatalogueOperation.IsCatalogueOnly(Utf8GraphQLParser.Parse(query), operationName));
    }
}
