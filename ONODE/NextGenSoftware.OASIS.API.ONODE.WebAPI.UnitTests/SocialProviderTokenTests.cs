using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// A social provider's access token travels only in the request body (never in a URL, where proxies and access logs keep
/// it) and is never sent back by the API.
/// </summary>
public sealed class SocialProviderTokenTests
{
    private static async Task<(WebApplication App, HttpClient Client)> StartAsync(Guid avatar)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(SocialController).Assembly);
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = avatar };
            await next(context);
        });
        app.MapControllers();
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return (app, new HttpClient { BaseAddress = new Uri(address) });
    }

    [Fact]
    public async Task A_token_in_the_query_string_is_refused_and_never_stored()
    {
        var avatar = Guid.NewGuid();
        var (app, client) = await StartAsync(avatar);
        await using var _ = app;
        using var __ = client;

        var response = await client.PostAsync("/api/social/register-social-provider?providerName=Mastodon&accessToken=query-secret-1", null);

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnsupportedMediaType, response.StatusCode.ToString());
        var listed = await client.GetStringAsync("/api/social/registered-providers");
        Assert.DoesNotContain("query-secret-1", listed);
    }

    [Fact]
    public async Task The_registered_provider_list_never_contains_the_token()
    {
        var avatar = Guid.NewGuid();
        var (app, client) = await StartAsync(avatar);
        await using var _ = app;
        using var __ = client;

        await RegisterAsync(client, "body-secret-2");
        var listed = await client.GetStringAsync("/api/social/registered-providers");

        Assert.Contains("Mastodon", listed);
        Assert.DoesNotContain("body-secret-2", listed);
    }

    private static async Task RegisterAsync(HttpClient client, string token)
    {
        var response = await client.PostAsJsonAsync("/api/social/register-social-provider", new { providerName = "Mastodon", accessToken = token });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
