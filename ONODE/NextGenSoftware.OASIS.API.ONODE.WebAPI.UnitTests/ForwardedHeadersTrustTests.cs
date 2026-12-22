using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The client address and scheme come from X-Forwarded-For and X-Forwarded-Proto only when the connection is from a trusted
/// proxy network, and X-Forwarded-Host never changes the request's host.
/// </summary>
public sealed class ForwardedHeadersTrustTests
{
    private const string PublicHost = "api.web4.oasisomniverse.one";

    private static async Task<HttpContext> SendAsync(string remote, Action<HttpRequest> headers)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        NextGenSoftware.OASIS.API.Core.Services.Hosting.TrustedProxyForwarding.UseOASISForwardedHeaders(app);
        app.Run(_ => Task.CompletedTask);
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        context.Request.Scheme = "http";
        context.Request.Host = new HostString(PublicHost);
        headers(context.Request);
        await app.Build()(context);
        return context;
    }

    [Fact]
    public async Task A_caller_outside_the_proxy_networks_keeps_its_own_address_and_scheme()
    {
        var context = await SendAsync("203.0.113.7", request =>
        {
            request.Headers["X-Forwarded-For"] = "1.2.3.4";
            request.Headers["X-Forwarded-Proto"] = "https";
        });

        Assert.Equal("203.0.113.7", context.Connection.RemoteIpAddress!.ToString());
        Assert.Equal("http", context.Request.Scheme);
    }

    [Theory]
    [InlineData("203.0.113.7")]
    [InlineData("10.0.0.5")]
    public async Task X_Forwarded_Host_never_changes_the_host(string remote)
    {
        var context = await SendAsync(remote, request => request.Headers["X-Forwarded-Host"] = "evil.example");

        Assert.Equal(PublicHost, context.Request.Host.Value);
    }

    [Fact]
    public async Task Behind_a_trusted_proxy_the_real_client_and_scheme_are_used()
    {
        var context = await SendAsync("10.0.0.2", request =>
        {
            request.Headers["X-Forwarded-For"] = "6.6.6.6, 10.0.0.1";
            request.Headers["X-Forwarded-Proto"] = "https";
        });

        // Only the entry the proxy appended counts; what the client put before it is never the client address.
        Assert.Equal("10.0.0.1", NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(context));
        Assert.Equal("https", context.Request.Scheme);
    }

    [Fact]
    public async Task A_rate_limiter_keyed_on_the_client_address_separates_clients_behind_one_proxy()
    {
        // The WEB6-WEB10 and STAR limiters partition on Connection.RemoteIpAddress; behind the shared helper that is the
        // real client, so one client filling its window does not lock out the next one arriving through the same proxy.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRateLimiter(options => (options.RejectionStatusCode, options.GlobalLimiter) = (429, System.Threading.RateLimiting.PartitionedRateLimiter.Create<HttpContext, string>(context =>
            System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 1, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }))));
        await using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        NextGenSoftware.OASIS.API.Core.Services.Hosting.TrustedProxyForwarding.UseOASISForwardedHeaders(app);
        app.UseRateLimiter();
        app.Run(context => { context.Response.StatusCode = 200; return Task.CompletedTask; });
        var pipeline = app.Build();

        async Task<int> FromAsync(string client)
        {
            var context = new DefaultHttpContext { RequestServices = provider };
            context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.2");
            context.Request.Headers["X-Forwarded-For"] = client;
            await pipeline(context);
            return context.Response.StatusCode;
        }

        Assert.Equal(200, await FromAsync("198.51.100.1"));
        Assert.Equal(429, await FromAsync("198.51.100.1"));
        Assert.Equal(200, await FromAsync("198.51.100.2"));
    }

    [Fact]
    public void A_trusted_network_that_is_not_a_cidr_stops_start_up()
        => Assert.Throws<FormatException>(() => NextGenSoftware.OASIS.API.Core.Services.Hosting.TrustedProxyForwarding.CreateOptions(new[] { "10.0.0.0/8", "railway" }));

    [Fact]
    public void An_empty_list_trusts_no_proxy_not_even_loopback()
    {
        var options = NextGenSoftware.OASIS.API.Core.Services.Hosting.TrustedProxyForwarding.CreateOptions(Array.Empty<string>());
        Assert.Empty(options.KnownIPNetworks);
        Assert.Empty(options.KnownProxies);
    }
}

/// <summary>Every hosted API sets up forwarded headers through the one shared helper and never on its own.</summary>
public sealed class ForwardedHeadersHostWiringTests
{
    public static IEnumerable<object[]> Hosts() => new[]
    {
        "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Startup.cs",
        "WEB6/NextGenSoftware.OASIS.Web6.WebAPI/Program.cs",
        "WEB7/NextGenSoftware.OASIS.Web7.WebAPI/Program.cs",
        "WEB8/NextGenSoftware.OASIS.Web8.WebAPI/Program.cs",
        "WEB9/NextGenSoftware.OASIS.Web9.WebAPI/Program.cs",
        "WEB10/NextGenSoftware.OASIS.Web10.WebAPI/Program.cs",
        "STAR ODK/NextGenSoftware.OASIS.STAR.WebAPI/Program.cs"
    }.Select(path => new object[] { path });

    [Theory]
    [MemberData(nameof(Hosts))]
    public void The_host_uses_the_shared_trusted_proxy_helper(string relativePath)
    {
        var source = System.IO.File.ReadAllText(Path.Combine(RepositoryRoot(), relativePath));
        Assert.Contains("TrustedProxyForwarding.UseOASISForwardedHeaders(app)", source);
        Assert.DoesNotContain("UseForwardedHeaders(", source);
        Assert.DoesNotContain("ForwardedHeaders.XForwardedHost", source);
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "WEB7")) && Directory.Exists(Path.Combine(dir.FullName, "ONODE")))
                return dir.FullName;
        throw new DirectoryNotFoundException("Repository root not found above the test output.");
    }
}
