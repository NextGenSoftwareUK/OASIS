using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The WEB4 request pipeline for the OAuth endpoints over HTTP: endpoint routing, the browser CORS policies from Startup, the
/// bearer middleware (JwtMiddleware) and the real controllers, in the order Startup.Configure runs them, on a TestServer. The
/// OIDC settings, avatar manager and store are those of the <see cref="OidcTestHost"/> it is started with.
/// </summary>
internal sealed class OidcPipelineHost : IAsyncDisposable
{
    private readonly IHost _host;

    private OidcPipelineHost(IHost host)
    {
        _host = host;
        Client = host.GetTestClient();
    }

    public HttpClient Client { get; }

    /// <summary>The controllers served: the OAuth endpoints, a plain API route (HealthController) and a controller with an
    /// unnamed [EnableCors()] (KarmaController).</summary>
    private static readonly Type[] Controllers = { typeof(OidcController), typeof(HealthController), typeof(KarmaController) };

    public static async Task<OidcPipelineHost> StartAsync(OidcTestHost oidc)
    {
        var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    Startup.AddBrowserCors(services, oidc.Dna.OASIS.Security.Oidc.HubOrigins);
                    services.AddControllers()
                        .AddJsonOptions(options => Startup.ConfigureApiJson(options.JsonSerializerOptions))
                        .ConfigureApplicationPartManager(manager =>
                        {
                            manager.ApplicationParts.Clear();
                            manager.ApplicationParts.Add(new AssemblyPart(typeof(OidcController).Assembly));
                            foreach (var provider in manager.FeatureProviders.OfType<ControllerFeatureProvider>().ToList())
                                manager.FeatureProviders.Remove(provider);
                            manager.FeatureProviders.Add(new OnlyThese(Controllers));
                        });
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    Startup.ConfigureBrowserCors(app, new SandboxSettings());
                    app.UseMiddleware<JwtMiddleware>();
                    app.UseEndpoints(endpoints => endpoints.MapControllers());
                }))
            .StartAsync();
        return new OidcPipelineHost(host);
    }

    /// <summary>Sends a request with the given method, path and headers (null values are left out).</summary>
    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, params (string Name, string? Value)[] headers)
    {
        var request = new HttpRequestMessage(method, path);
        foreach (var (name, value) in headers)
            if (value != null)
                request.Headers.TryAddWithoutValidation(name, value);
        return Client.SendAsync(request);
    }

    /// <summary>A CORS preflight for a GET with the Authorization and Accept headers.</summary>
    public Task<HttpResponseMessage> PreflightAsync(string path, string origin, string method = "GET", string headers = "authorization,accept")
        => SendAsync(HttpMethod.Options, path, ("Origin", origin), ("Access-Control-Request-Method", method), ("Access-Control-Request-Headers", headers));

    public static string Header(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values) ? string.Join(",", values)
            : response.Content.Headers.TryGetValues(name, out var content) ? string.Join(",", content) : "";

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }

    private sealed class OnlyThese(IEnumerable<Type> controllers) : ControllerFeatureProvider
    {
        private readonly HashSet<Type> _controllers = controllers.ToHashSet();

        protected override bool IsController(TypeInfo typeInfo) => _controllers.Contains(typeInfo.AsType());
    }
}
