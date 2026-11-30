using System.Net.Http.Json;
using System.Text.Json;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.RestTransport;
using Xunit;
#if WEB4
using NextGenSoftware.OASIS.API.RestTransport.Web4;
using NextGenSoftware.OASIS.API.RestTransport.Web4.Protos;
#elif WEB5
using NextGenSoftware.OASIS.API.RestTransport.Web5;
using NextGenSoftware.OASIS.API.RestTransport.Web5.Protos;
#else
using NextGenSoftware.OASIS.API.RestTransport.Web6;
using NextGenSoftware.OASIS.API.RestTransport.Web6.Protos;
#endif

public sealed class Query { public string Ping() => "pong"; }
public sealed class Mutation { public string Noop() => "ok"; }

public class RestTransportTests
{
    // A stand-in REST pipeline: authorizes the caller and echoes what the route received.
    private static async Task<WebApplication> Host()
    {
        Environment.SetEnvironmentVariable("OASIS_REST_TRANSPORT", "true");
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddRestOperationDispatcher();
        builder.Services.AddGrpc();
        builder.Services.AddGraphQLServer().AddQueryType<Query>().AddMutationType<Mutation>().AddRestOperationFields();
        var app = builder.Build();
        app.UseRestOperationDispatcher();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/graphql") || context.Request.ContentType == "application/grpc")
            { await next(); return; }
            if (context.Request.Headers.Authorization != "Bearer good") { context.Response.StatusCode = 401; return; }
            string body = await new StreamReader(context.Request.Body).ReadToEndAsync();
            await context.Response.WriteAsJsonAsync(new { method = context.Request.Method, path = context.Request.Path.Value, query = context.Request.QueryString.Value, body });
        });
        app.UseRouting();
        app.MapRestOperationGrpcServices();
        app.MapGraphQL();
        await app.StartAsync();
        return app;
    }

    [Fact]
    public async Task EveryGeneratedFieldBuildsIntoTheSchema()
    {
        await using var app = await Host();
        var schema = await app.GetTestClient().GetStringAsync("/graphql?sdl");
        var expected = typeof(RestGraphQLFields).Assembly.GetTypes()
            .Where(t => t.Name.StartsWith("Rest") && (t.Name.EndsWith("Query") || t.Name.EndsWith("Mutation")) && t.IsSealed && !t.IsAbstract)
            .SelectMany(t => t.GetMethods().Where(m => m.DeclaringType == t))
            .Select(m => m.GetCustomAttributes(typeof(HotChocolate.GraphQLNameAttribute), false).Cast<HotChocolate.GraphQLNameAttribute>().SingleOrDefault())
            .Where(a => a != null).Select(a => a!.Name).ToList();
        Assert.NotEmpty(expected);
        Assert.All(expected, name => Assert.Contains($" {name}(", schema));
    }

    [Fact]
    public async Task GraphQlFieldRunsTheRestRouteWithTheCallersToken()
    {
        await using var app = await Host();
        var fields = typeof(RestGraphQLFields).Assembly.GetTypes().Where(t => t.Name.StartsWith("Rest") && t.Name.EndsWith("Mutation"))
            .SelectMany(t => t.GetMethods().Where(m => m.DeclaringType == t))
            .Select(m => ((HotChocolate.GraphQLNameAttribute)m.GetCustomAttributes(typeof(HotChocolate.GraphQLNameAttribute), false)[0]).Name);

        async Task<JsonElement> Call(string field, string token)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/graphql")
            { Content = JsonContent.Create(new { query = "mutation { " + field + "(body: \"{}\") { status body } }" }) };
            request.Headers.Add("Authorization", "Bearer " + token);
            var json = await (await app.GetTestClient().SendAsync(request)).Content.ReadFromJsonAsync<JsonElement>();
            return json.GetProperty("data").GetProperty(field);
        }

        // A route that needs path values answers 400 first; use one that does not.
        foreach (var field in fields)
        {
            var allowed = await Call(field, "good");
            if (allowed.GetProperty("status").GetInt32() == 400) continue;
            Assert.Equal(200, allowed.GetProperty("status").GetInt32());
            Assert.Contains("\"body\":\"{}\"", allowed.GetProperty("body").GetString());
            Assert.Equal(401, (await Call(field, "bad")).GetProperty("status").GetInt32());
            return;
        }
        Assert.Fail("No generated mutation without path values.");
    }

    [Fact]
    public async Task GrpcMethodRunsTheRestRouteWithTheCallersToken()
    {
        await using var app = await Host();
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = app.GetTestServer().CreateHandler() });
        var clients = typeof(RestGrpcEndpoints).Assembly.GetTypes().Where(t => t.IsClass && t.Name.StartsWith("Rest") && t.Name.EndsWith("ServiceClient"));
        foreach (var type in clients)
        {
            var client = Activator.CreateInstance(type, channel)!;
            foreach (var call in type.GetMethods().Where(m => m.DeclaringType == type && m.ReturnType == typeof(AsyncUnaryCall<RestResponse>)
                         && m.GetParameters().Length == 4))
            {
                async Task<RestResponse> Call(string token) => await ((AsyncUnaryCall<RestResponse>)call.Invoke(client,
                    new object?[] { new RestRequest(), new Metadata { { "authorization", "Bearer " + token } }, null, default(CancellationToken) })!).ResponseAsync;
                var allowed = await Call("good");
                if (allowed.Status == 400) continue;
                Assert.Equal(200, allowed.Status);
                Assert.Equal(401, (await Call("bad")).Status);
                return;
            }
        }
        Assert.Fail("No generated rpc without path values.");
    }

    [Fact]
    public void RoutesResolveByTheSuppliedValuesAndRefuseTraversal()
    {
        var routes = new RestRoute[] { new("GET", "/api/x"), new("GET", "/api/x/{id:Guid}"), new("GET", "/api/x/{id}/{provider}") };
        Assert.Null(RestOperationDispatcher.Resolve(routes, new Dictionary<string, string>(), out _, out var bare));
        Assert.Equal("/api/x", bare);
        Assert.Null(RestOperationDispatcher.Resolve(routes, new Dictionary<string, string> { ["id"] = "a/b", ["provider"] = "p" }, out _, out var two));
        Assert.Equal("/api/x/a%2Fb/p", two);
        Assert.NotNull(RestOperationDispatcher.Resolve(routes, new Dictionary<string, string> { ["id"] = ".." }, out _, out _));
        Assert.NotNull(RestOperationDispatcher.Resolve(routes, new Dictionary<string, string> { ["other"] = "1" }, out _, out _));
    }
}
