using System.Reflection;
using Xunit;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class FileUploadBindingTests
{
    // Observe MVC's real action arguments without writing to any storage provider.
    private sealed class Capture : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext context)
            => context.Result = new JsonResult(context.ActionArguments);
    }

    [Fact]
    public async Task UploadFileBindsJsonBytesWithQueryAndRequiresAvatar()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var mvc = builder.Services.AddControllers(options => options.Filters.Add(new Capture()))
            .AddJsonOptions(o => Startup.ConfigureApiJson(o.JsonSerializerOptions));
        mvc.PartManager.ApplicationParts.Clear();
        mvc.PartManager.ApplicationParts.Add(new TypesPart());
        await using var app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (context.Request.Headers.Authorization == "Bearer fixture")
                context.Items["Avatar"] = new CoreAvatar();
            await next();
        });
        app.MapControllers();
        await app.StartAsync();
        using var client = app.GetTestClient();
        const string path = "/api/files/upload-file?fileName=leaf%20%26%20sky.png&contentType=image%2Fpng&description=a%2Bb";
        byte[] bytes = { 0, 1, 128, 255 };
        using var denied = await client.PostAsJsonAsync(path, bytes);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", "fixture");
        using var accepted = await client.PostAsJsonAsync(path, bytes);
        accepted.EnsureSuccessStatusCode();
        var args = await accepted.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal(bytes, args.GetProperty("fileData").GetBytesFromBase64());
        Assert.Equal("leaf & sky.png", args.GetProperty("fileName").GetString());
        Assert.Equal("image/png", args.GetProperty("contentType").GetString());
        Assert.Equal("a+b", args.GetProperty("description").GetString());
    }

    private sealed class TypesPart : ApplicationPart, IApplicationPartTypeProvider
    {
        public override string Name => "File upload";
        public IEnumerable<System.Reflection.TypeInfo> Types => new[] { typeof(FilesController).GetTypeInfo() };
    }
}
