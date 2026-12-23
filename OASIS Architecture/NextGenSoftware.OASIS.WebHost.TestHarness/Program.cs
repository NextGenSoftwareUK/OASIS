using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using NextGenSoftware.OASIS.WebHost;

var builder = WebApplication.CreateBuilder();
builder.WebHost.UseUrls("http://127.0.0.1:0");
await using var app = builder.Build();
app.UseMiddleware<JwtMiddleware>();
app.UseMiddleware<ApiKeyMiddleware>();
app.MapGet("/health", () => "ok");
await app.StartAsync();
using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

Console.WriteLine($"anonymous /health: {(int)(await client.GetAsync("/health")).StatusCode}");
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", "abc");
var refused = (int)(await client.GetAsync("/health")).StatusCode;
Console.WriteLine($"bad credential /health: {refused}");
return refused == 401 ? 0 : 1;
