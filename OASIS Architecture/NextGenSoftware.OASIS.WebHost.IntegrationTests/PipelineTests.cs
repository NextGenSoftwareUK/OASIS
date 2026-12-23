using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace NextGenSoftware.OASIS.WebHost.IntegrationTests
{
    public class PipelineTests
    {
        [Fact]
        public async Task RealHostServesAnonymousRequestsAndRefusesBadCredentials()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            await using var app = builder.Build();
            app.UseMiddleware<JwtMiddleware>();
            app.UseMiddleware<ApiKeyMiddleware>();
            app.MapGet("/health", () => "ok");
            await app.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

            Assert.Equal("ok", await client.GetStringAsync("/health"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", "abc");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/health")).StatusCode);
        }
    }
}
