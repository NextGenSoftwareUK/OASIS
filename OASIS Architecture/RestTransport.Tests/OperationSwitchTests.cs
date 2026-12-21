using System.Net;
using System.Net.Http.Json;
using System.Text;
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
#elif WEB5
using NextGenSoftware.OASIS.API.RestTransport.Web5;
#else
using NextGenSoftware.OASIS.API.RestTransport.Web6;
#endif

[CollectionDefinition("Process environment", DisableParallelization = true)]
public sealed class ProcessEnvironment { }

/// <summary>Runs the registration calls every host makes, with OASIS_DISABLED_OPERATIONS set.</summary>
[Collection("Process environment")]
public class OperationSwitchTests
{
    private static async Task<WebApplication> Host(string? disabled)
    {
        Environment.SetEnvironmentVariable("OASIS_REST_TRANSPORT", "true");
        Environment.SetEnvironmentVariable(OperationSwitch.Variable, disabled);
        try
        {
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
                await context.Response.WriteAsync("ran:" + await new StreamReader(context.Request.Body).ReadToEndAsync());
            });
            app.UseRouting();
            app.MapRestOperationGrpcServices();
            app.MapGraphQL();
            await app.StartAsync();
            return app;
        }
        finally { Environment.SetEnvironmentVariable(OperationSwitch.Variable, null); }
    }

    private static Task<HttpResponseMessage> Send(WebApplication app, string method, string path, string? body = null)
        => app.GetTestClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
            { Content = body == null ? null : new StringContent(body, Encoding.UTF8, "application/json") });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ;\n")]
    public async Task EmptySettingChangesNothing(string? setting)
    {
        await using var app = await Host(setting);
        Assert.Equal("ran:{}", await (await Send(app, "POST", "/mcp", "{}")).Content.ReadAsStringAsync());
        Assert.Equal("pong", (await GraphQl(app, "{ ping }")).GetProperty("data").GetProperty("ping").GetString());
    }

    [Theory]
    [InlineData("/api/reports", "GET", "/api/reports", true)]
    [InlineData("/api/reports", "GET", "/API/Reports/", true)]
    [InlineData("/api/reports", "GET", "/api/%72eports", true)]
    [InlineData("/api/reports", "GET", "/api/reports?x=1", true)]
    [InlineData("/api/reports", "GET", "/api/reports/1", false)]
    [InlineData("/api/reports", "GET", "/api/reports-public", false)]
    [InlineData("/api/reports/*", "GET", "/api/reports/1/a%2Fb%0Ac", true)]
    [InlineData("/api/*/secret", "GET", "/api/a/b/secret", true)]
    [InlineData("POST /api/reports", "POST", "/api/reports", true)]
    [InlineData("post /api/reports", "POST", "/api/reports", true)]
    [InlineData("POST /api/reports", "GET", "/api/reports", false)]
    [InlineData("/other\n/api/reports;/third", "GET", "/api/reports", true)]
    [InlineData("/mcp*", "POST", "/mcp", true)]
    [InlineData("/mcp*", "GET", "/mcp/sse", true)]
    [InlineData("/graphql*", "POST", "/graphql", true)]
    [InlineData("/api/reports", "OPTIONS", "/api/reports", false)]
    public async Task ListedRequestsAnswer503(string setting, string method, string path, bool disabled)
    {
        await using var app = await Host(setting);
        using var response = await Send(app, method, path, method == "POST" ? "{}" : null);
        Assert.Equal(disabled ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK, response.StatusCode);
        if (!disabled) return;
        Assert.Contains(OperationSwitch.Code, await response.Content.ReadAsStringAsync());
        Assert.Equal("*", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Theory]
    [InlineData("""{"method":"tools/call","params":{"name":"report_create"}}""", true)]
    [InlineData("""{"method":"tools/call","params":{"name":"REPORT_create"}}""", true)]
    [InlineData("""{"method":"tools/call","params":{"name":"report_create"}}""", true)]
    [InlineData("""[{"method":"ping"},{"method":"tools/call","params":{"name":"report_create"}}]""", true)]
    [InlineData("""{"method":"tools/call","params":{"name":"report_create","name":"report_list"}}""", true)]
    [InlineData("""{"params":{"name":"report_list"},"params":{"name":"report_create"}}""", true)]
    [InlineData("{not json", true)]
    [InlineData("""{"method":"tools/call","params":{"name":"report_list"}}""", false)]
    [InlineData("""{"method":"tools/list"}""", false)]
    public async Task ListedMcpToolsAnswer503AndOthersKeepTheirBody(string body, bool disabled)
    {
        await using var app = await Host("mcp:report_create, mcp:admin_*");
        using var response = await Send(app, "POST", "/mcp", body);
        Assert.Equal(disabled ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK, response.StatusCode);
        if (!disabled) Assert.Equal("ran:" + body, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("{ ping }")]
    [InlineData("{ other: ping }")]
    [InlineData("query { ...f } fragment f on Query { ping }")]
    public async Task ListedGraphQlFieldIsRefusedHoweverItIsWritten(string query)
    {
        await using var app = await Host("graphql:PING");
        var json = (await GraphQl(app, query)).GetRawText();
        Assert.Contains(OperationSwitch.Code, json);
        Assert.DoesNotContain("pong", json);
        Assert.Contains("ok", (await GraphQl(app, "mutation { noop }")).GetRawText());
    }

    [Fact]
    public async Task GeneratedOperationIsDisabledWithItsRestRoute()
    {
        var field = typeof(RestGraphQLFields).Assembly.GetTypes().Where(t => t.Name.StartsWith("Rest") && t.Name.EndsWith("Mutation"))
            .SelectMany(t => t.GetMethods().Where(m => m.DeclaringType == t))
            .Select(m => ((HotChocolate.GraphQLNameAttribute)m.GetCustomAttributes(typeof(HotChocolate.GraphQLNameAttribute), false)[0]).Name).ToArray();
        async Task<int[]> Statuses(string? setting)
        {
            await using var app = await Host(setting);
            var found = new List<int>();
            foreach (var name in field.Take(20))
                if ((await GraphQl(app, "mutation { " + name + "(body: \"{}\") { status } }")).TryGetProperty("data", out var data)
                    && data.ValueKind == JsonValueKind.Object && data.GetProperty(name).ValueKind == JsonValueKind.Object)
                    found.Add(data.GetProperty(name).GetProperty("status").GetInt32());
            return found.ToArray();
        }
        Assert.Contains(200, await Statuses(null));
        var disabled = await Statuses("/api/*, /v1/*");
        Assert.Contains(503, disabled);
        Assert.DoesNotContain(200, disabled);
    }

    [Fact]
    public async Task GrpcClientSeesUnavailable()
    {
        await using var app = await Host("/reports.ReportService/Create");
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = app.GetTestServer().CreateHandler() });
        var bytes = Marshallers.Create(value => value, value => value);
        async Task<StatusCode> Call(string name) => (await Assert.ThrowsAsync<RpcException>(() => channel.CreateCallInvoker().AsyncUnaryCall(
            new Method<byte[], byte[]>(MethodType.Unary, "reports.ReportService", name, bytes, bytes), null, default, Array.Empty<byte>()).ResponseAsync)).StatusCode;
        Assert.Equal(StatusCode.Unavailable, await Call("Create"));
        Assert.Equal(StatusCode.Unimplemented, await Call("List"));
    }

    [Theory]
    [InlineData("api/reports")]
    [InlineData("/api/a b")]
    [InlineData("grpc:Thing")]
    [InlineData("graphql:")]
    public async Task UnreadableEntryStopsTheHost(string setting)
        => Assert.Contains(setting, (await Assert.ThrowsAsync<InvalidOperationException>(() => Host(setting))).Message);

    private static async Task<JsonElement> GraphQl(WebApplication app, string query)
        => await (await app.GetTestClient().PostAsJsonAsync("/graphql", new { query })).Content.ReadFromJsonAsync<JsonElement>();
}
