using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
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

[Collection("Process environment")]
public class RestTransportTests
{
#if WEB4
    [Theory]
    [InlineData("GraphQL")]
    [InlineData("gRPC")]
    [InlineData("gRPC-Web")]
    public async Task FileUploadForwardsBytesQueryAndIdentity(string protocol)
    {
        await using var app = await Host();
        var fields = new Dictionary<string,string> { ["fileName"] = "leaf & sky.png", ["contentType"] = "image/png", ["description"] = "a+b" };
        string body = JsonSerializer.Serialize(new byte[] { 0, 1, 128, 255 });
        async Task<(int status, string payload)> Call(string token)
        {
            if (protocol == "GraphQL")
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/graphql");
                request.Headers.Add("Authorization", "Bearer " + token);
                request.Content = JsonContent.Create(new {
                    query = "mutation($q:String,$body:String){filesUploadFile(query:$q,body:$body){status body}}",
                    variables = new { q = JsonSerializer.Serialize(fields), body }
                });
                using var response = await app.GetTestClient().SendAsync(request);
                var json = await response.Content.ReadFromJsonAsync<JsonElement>();
                var result = json.GetProperty("data").GetProperty("filesUploadFile");
                return (result.GetProperty("status").GetInt32(), result.GetProperty("body").GetString() ?? "");
            }
            bool web = protocol == "gRPC-Web";
            HttpMessageHandler handler = app.GetTestServer().CreateHandler();
            if (web) handler = new Grpc.Net.Client.Web.GrpcWebHandler(handler);
            using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions {
                HttpHandler = handler, DisposeHttpClient = true,
                HttpVersion = web ? System.Net.HttpVersion.Version11 : System.Net.HttpVersion.Version20,
                HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact
            });
            var rpc = new RestFilesService.RestFilesServiceClient(channel);
            var message = new RestRequest { BodyJson = body };
            message.Query.Add(fields);
            var reply = await rpc.UploadFileAsync(message, new Metadata { { "authorization", "Bearer " + token } });
            return (reply.Status, reply.Body);
        }
        Assert.Equal(401, (await Call("bad")).status);
        var accepted = await Call("good");
        Assert.Equal(200, accepted.status);
        using var echo = JsonDocument.Parse(accepted.payload);
        Assert.Equal("POST", echo.RootElement.GetProperty("method").GetString());
        Assert.Equal("/api/files/upload-file", echo.RootElement.GetProperty("path").GetString());
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(echo.RootElement.GetProperty("query").GetString());
        foreach (var field in fields) Assert.Equal(field.Value, query[field.Key].ToString());
        Assert.Equal(body, echo.RootElement.GetProperty("body").GetString());
    }
#endif

#if WEB5
    [Theory]
    [InlineData("GraphQL")]
    [InlineData("gRPC")]
    [InlineData("gRPC-Web")]
    public async Task MapBindingForwardsQuestIdPayloadAndIdentity(string protocol)
    {
        await using var app = await Host();
        string id = Guid.NewGuid().ToString();
        const string body = """{"map":"garden","objective":"gate"}""";
        async Task<(int status, string payload)> Call(string token, bool includeId)
        {
            if (protocol == "GraphQL")
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/graphql");
                request.Headers.Add("Authorization", "Bearer " + token);
                request.Content = JsonContent.Create(new {
                    query = "mutation($path:String,$body:String){questsBindMapObjective(path:$path,body:$body){status body}}",
                    variables = new { path = includeId ? JsonSerializer.Serialize(new { id }) : null, body }
                });
                using var response = await app.GetTestClient().SendAsync(request);
                var json = await response.Content.ReadFromJsonAsync<JsonElement>();
                var result = json.GetProperty("data").GetProperty("questsBindMapObjective");
                return (result.GetProperty("status").GetInt32(), result.GetProperty("body").GetString() ?? "");
            }
            bool web = protocol == "gRPC-Web";
            HttpMessageHandler handler = app.GetTestServer().CreateHandler();
            if (web) handler = new Grpc.Net.Client.Web.GrpcWebHandler(handler);
            using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions {
                HttpHandler = handler, DisposeHttpClient = true,
                HttpVersion = web ? System.Net.HttpVersion.Version11 : System.Net.HttpVersion.Version20,
                HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact
            });
            var rpc = new RestQuestsService.RestQuestsServiceClient(channel);
            var message = new RestRequest { BodyJson = body };
            if (includeId) message.Path["id"] = id;
            var reply = await rpc.BindMapObjectiveAsync(message, new Metadata { { "authorization", "Bearer " + token } });
            return (reply.Status, reply.Body);
        }
        Assert.Equal((400, "The path values match no route. Routes: POST /api/Quests/{id:guid}/bind-objective"), await Call("good", false));
        Assert.Equal(401, (await Call("bad", true)).status);
        var accepted = await Call("good", true);
        Assert.Equal(200, accepted.status);
        using var echo = JsonDocument.Parse(accepted.payload);
        Assert.Equal("POST", echo.RootElement.GetProperty("method").GetString());
        Assert.Equal($"/api/Quests/{id}/bind-objective", echo.RootElement.GetProperty("path").GetString());
        Assert.Equal(body, echo.RootElement.GetProperty("body").GetString());
    }
#endif

    // A stand-in REST pipeline: authorizes the caller and echoes what the route received.
    private static async Task<WebApplication> Host(List<string>? metered = null, X509Certificate2? tls = null)
    {
        Environment.SetEnvironmentVariable("OASIS_REST_TRANSPORT", "true");
        var builder = WebApplication.CreateBuilder();
        if (tls == null) builder.WebHost.UseTestServer();
        else
        {
            builder.Configuration["Kestrel:Endpoints:Grpc:Url"] = "https://127.0.0.1:0";
            builder.Configuration["Kestrel:Endpoints:Grpc:Protocols"] = "Http2";
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Listen(IPAddress.Loopback, 0);
                options.ConfigureHttpsDefaults(https => https.ServerCertificate = tls);
            });
        }
        builder.Services.AddRestOperationDispatcher();
        builder.Services.AddGrpc();
        builder.Services.AddGraphQLServer().AddQueryType<Query>().AddMutationType<Mutation>().AddRestOperationFields();
        var app = builder.Build();
        app.UseRestOperationDispatcher();
        app.UseMeteringExceptGeneratedCarriers(branch => branch.Use(async (context, next) =>
        {
            metered?.Add(context.Request.Path.Value!);
            await next();
        }));
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/graphql") || context.Request.ContentType?.StartsWith("application/grpc", StringComparison.OrdinalIgnoreCase) == true)
            { await next(); return; }
            if (context.Request.Headers.Authorization != "Bearer good") { context.Response.StatusCode = 401; return; }
            string body = await new StreamReader(context.Request.Body).ReadToEndAsync();
            await context.Response.WriteAsJsonAsync(new { method = context.Request.Method, path = context.Request.Path.Value, query = context.Request.QueryString.Value, body });
        });
        app.UseRouting();
        // Preserve gRPC calls through HTTP/1.1 upstream proxies. Native HTTP/2 uses the same services.
        app.UseGrpcWeb(new global::Microsoft.AspNetCore.Builder.GrpcWebOptions { DefaultEnabled = true });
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GrpcMethodRunsTheRestRouteWithTheCallersToken(bool web)
    {
        await using var app = await Host();
        HttpMessageHandler transport = app.GetTestServer().CreateHandler();
        if (web) transport = new Grpc.Net.Client.Web.GrpcWebHandler(transport);
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = transport, HttpVersion = web ? System.Net.HttpVersion.Version11 : System.Net.HttpVersion.Version20, HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact });
        await CheckGrpcAuth(channel);
    }

    [Fact]
    public async Task GrpcMethodUsesTlsAndHttp2BesideThePlainHttpListener()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, System.Security.Cryptography.HashAlgorithmName.SHA256,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
        using var cert = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null);
        await using var app = await Host(tls: cert);
        Assert.Single(app.Urls, url => url.StartsWith("http://"));
        var address = Assert.Single(app.Urls, url => url.StartsWith("https://"));
        using var handler = new SocketsHttpHandler { UseProxy = false };
        handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            CustomTrustStore = { cert }
        };
        using var probeHandler = new SocketsHttpHandler { UseProxy = false };
        probeHandler.SslOptions.CertificateChainPolicy = handler.SslOptions.CertificateChainPolicy;
        using var probe = new HttpClient(probeHandler, disposeHandler: false)
        {
            BaseAddress = new Uri(address), DefaultRequestVersion = HttpVersion.Version20,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact
        };
        probe.DefaultRequestHeaders.Authorization = new("Bearer", "good");
        using var rest = await probe.GetAsync("/api/avatar");
        Assert.Equal(HttpStatusCode.NotFound, rest.StatusCode);
        using var body = new ByteArrayContent(Array.Empty<byte>());
        body.Headers.ContentType = new("application/grpc");
        using var fakeRpc = await probe.PostAsync("/graphql", body);
        Assert.Equal(HttpStatusCode.NotFound, fakeRpc.StatusCode);
        using var ordinary = new HttpClient();
        using var unauthenticated = await ordinary.GetAsync(app.Urls.Single(u => u.StartsWith("http://")) + "/api/avatar");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var channel = GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            HttpHandler = handler, HttpVersion = HttpVersion.Version20, HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact
        });
        await CheckGrpcAuth(channel);
    }

    private static async Task CheckGrpcAuth(GrpcChannel channel)
    {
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

    private static string FirstGeneratedField(string root) => typeof(RestGraphQLFields).Assembly.GetTypes()
        .Where(t => t.Name.StartsWith("Rest") && t.Name.EndsWith(root) && t.IsSealed && !t.IsAbstract)
        .SelectMany(t => t.GetMethods().Where(m => m.DeclaringType == t))
        .Select(m => ((HotChocolate.GraphQLNameAttribute)m.GetCustomAttributes(typeof(HotChocolate.GraphQLNameAttribute), false)[0]).Name)
        .First();

    [Fact]
    public async Task GeneratedOperationsAreMeteredOnceAsTheirRestRoute()
    {
        var metered = new List<string>();
        await using var app = await Host(metered);
        var field = FirstGeneratedField("Mutation");

        async Task<List<string>> Send(string query)
        {
            metered.Clear();
            var request = new HttpRequestMessage(HttpMethod.Post, "/graphql") { Content = JsonContent.Create(new { query }) };
            request.Content.Headers.ContentLength = (await request.Content.ReadAsByteArrayAsync()).Length;
            request.Headers.Add("Authorization", "Bearer good");
            await app.GetTestClient().SendAsync(request);
            return metered.ToList();
        }

        var generated = await Send("mutation { " + field + "(body: \"{}\") { status } }");
        Assert.DoesNotContain("/graphql", generated);
        // A hand-written field, alone or mixed with a generated one, keeps the outer request metered.
        Assert.Contains("/graphql", await Send("mutation { noop }"));
        Assert.Contains("/graphql", await Send("mutation { noop " + field + "(body: \"{}\") { status } }"));
        Assert.Contains("/graphql", await Send("query { ping }"));
    }

    [Fact]
    public async Task OnlyGeneratedCarriersAreExempt()
    {
        var mutation = FirstGeneratedField("Mutation");
        Assert.True(RestOperationMetering.SelectsOnlyGeneratedFields("mutation { a: " + mutation + " { status } }"));
        // The same name under the other root type is not that field.
        Assert.False(RestOperationMetering.SelectsOnlyGeneratedFields("query { " + mutation + " { status } }"));
        Assert.False(RestOperationMetering.SelectsOnlyGeneratedFields("mutation { " + mutation + " { status } } query { ping }"));
        Assert.False(RestOperationMetering.SelectsOnlyGeneratedFields("query { __schema { types { name } } }"));
        Assert.False(RestOperationMetering.SelectsOnlyGeneratedFields("not graphql"));

        var context = new DefaultHttpContext();
        context.Request.Path = "/oasis.web4.rest.RestKeysService/Get";
        Assert.True(await RestOperationMetering.IsCarrierAsync(context));
        context.Request.Path = "/oasis.web4.KeysService/Get";
        Assert.False(await RestOperationMetering.IsCarrierAsync(context));
    }

    [Fact]
    public async Task GrpcCarrierIsNotMeteredButItsRouteIs()
    {
        var metered = new List<string>();
        await using var app = await Host(metered);
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = app.GetTestServer().CreateHandler() });
        var type = typeof(RestGrpcEndpoints).Assembly.GetTypes().First(t => t.IsClass && t.Name.StartsWith("Rest") && t.Name.EndsWith("ServiceClient"));
        var client = Activator.CreateInstance(type, channel)!;
        var call = type.GetMethods().First(m => m.DeclaringType == type && m.ReturnType == typeof(AsyncUnaryCall<RestResponse>) && m.GetParameters().Length == 4);
        var request = new RestRequest();
        await ((AsyncUnaryCall<RestResponse>)call.Invoke(client, new object?[] { request, new Metadata { { "authorization", "Bearer good" } }, null, default(CancellationToken) })!).ResponseAsync;
        Assert.DoesNotContain(metered, path => path.StartsWith("/oasis."));
    }

#if !WEB6
    // WEB4 and WEB5 have routes that take a file; WEB6 has none.
    [Fact]
    public async Task GrpcUploadStreamsTheFileToTheRouteAsMultipartAndOnlyAfterAuthorization()
    {
        await using var app = await Host();
        using var channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = app.GetTestServer().CreateHandler() });
        var (type, call) = typeof(RestGrpcEndpoints).Assembly.GetTypes().Where(t => t.IsClass && t.Name.EndsWith("ServiceClient"))
            .SelectMany(t => t.GetMethods().Where(m => m.DeclaringType == t && m.ReturnType == typeof(AsyncClientStreamingCall<RestUploadChunk, RestResponse>)
                && m.GetParameters().Length == 3).Select(m => (t, m))).First();
        var client = Activator.CreateInstance(type, channel)!;

        async Task<RestResponse> Upload(string token)
        {
            using var stream = (AsyncClientStreamingCall<RestUploadChunk, RestResponse>)call.Invoke(client,
                new object?[] { new Metadata { { "authorization", "Bearer " + token } }, null, default(CancellationToken) })!;
            var first = new RestUploadChunk { FileName = "a\"b.bin", Data = Google.Protobuf.ByteString.CopyFromUtf8("hello ") };
            first.Form.Add("Name", "runtime");
            first.Path.Add("avatarId", "11111111-1111-1111-1111-111111111111");
            if (!call.DeclaringType!.Name.Contains("Biometric") || !call.Name.Contains("ByAvatarId")) first.Path.Clear();
            await stream.RequestStream.WriteAsync(first);
            await stream.RequestStream.WriteAsync(new RestUploadChunk { Data = Google.Protobuf.ByteString.CopyFromUtf8("world") });
            await stream.RequestStream.CompleteAsync();
            return await stream.ResponseAsync;
        }

        var accepted = await Upload("good");
        Assert.Equal(200, accepted.Status);
        var received = JsonDocument.Parse(accepted.Body).RootElement.GetProperty("body").GetString()!;
        Assert.Contains("filename=\"ab.bin\"", received);
        Assert.Contains("hello world", received);
        Assert.Contains("name=\"Name\"", received);
        Assert.Equal(401, (await Upload("bad")).Status);
    }

    [Fact]
    public async Task GraphQlUploadSendsTheFileToTheRoute()
    {
        await using var app = await Host();
        var method = typeof(RestGraphQLFields).Assembly.GetTypes().Where(t => t.Name.StartsWith("Rest") && t.Name.EndsWith("Mutation"))
            .SelectMany(t => t.GetMethods().Where(m => m.DeclaringType == t && m.GetParameters().Any(p => p.Name == "file")))
            .OrderBy(m => m.Name.Length).First();
        var field = ((HotChocolate.GraphQLNameAttribute)method.GetCustomAttributes(typeof(HotChocolate.GraphQLNameAttribute), false)[0]).Name;

        var content = new MultipartFormDataContent
        {
            { new StringContent(JsonSerializer.Serialize(new { query = "mutation($file: Upload!) { " + field + "(file: $file) { status body } }", variables = new { file = (object?)null } })), "operations" },
            { new StringContent("{\"0\":[\"variables.file\"]}"), "map" },
            { new ByteArrayContent("hello upload"u8.ToArray()), "0", "voice.wav" }
        };
        var request = new HttpRequestMessage(HttpMethod.Post, "/graphql") { Content = content };
        request.Headers.Add("Authorization", "Bearer good");
        request.Headers.Add("GraphQL-preflight", "1");
        var text = await (await app.GetTestClient().SendAsync(request)).Content.ReadAsStringAsync();

        var result = JsonDocument.Parse(text).RootElement.GetProperty("data").GetProperty(field);
        Assert.Equal(200, result.GetProperty("status").GetInt32());
        Assert.Contains("hello upload", result.GetProperty("body").GetString());
    }
#endif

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
