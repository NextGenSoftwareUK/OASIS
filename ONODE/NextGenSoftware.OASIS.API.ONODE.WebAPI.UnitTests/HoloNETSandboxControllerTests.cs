using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

// Swaps the process-wide OASISDNAManager.OASISDNA and turns the sandbox on; shares the serial global-state collection.
[Collection("COSMIC hosted global state")]
public class HoloNETSandboxControllerTests : IDisposable
{
    private readonly OASISDNA original = OASISDNAManager.OASISDNA;
    private readonly Guid visitor = Guid.NewGuid();

    public HoloNETSandboxControllerTests() => OASISDNAManager.OASISDNA = new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } };

    public void Dispose()
    {
        OASISDNAManager.OASISDNA = original;
        HoloOasisOnDemand.Current = null;
        Environment.SetEnvironmentVariable("OASIS_HOLONET_SANDBOX_URL", null);
        Environment.SetEnvironmentVariable("OASIS_HOLONET_SANDBOX_TOKEN", null);
    }

    private HoloNETSandboxController Controller()
    {
        var context = new DefaultHttpContext();
        context.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = visitor };
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        return new HoloNETSandboxController { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    private static void TurnOn(int port)
    {
        OASISDNAManager.OASISDNA.OASIS.Sandbox.Enabled = true;
        Environment.SetEnvironmentVariable("OASIS_HOLONET_SANDBOX_URL", "http://127.0.0.1:" + port);
        Environment.SetEnvironmentVariable("OASIS_HOLONET_SANDBOX_TOKEN", "secret");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [Fact]
    public async Task AnswersNotFoundOnANodeThatDoesNotRunIt()
    {
        static void IsNotEnabled(IActionResult answer)
        {
            var result = Assert.IsType<ObjectResult>(answer);
            Assert.Equal(404, result.StatusCode);
            Assert.Contains("not enabled", Assert.IsType<NextGenSoftware.OASIS.Common.OASISResult<object>>(result.Value).Message);
        }
        IsNotEnabled(await Controller().GetStatus());
        IsNotEnabled(await Controller().GetData());
        Environment.SetEnvironmentVariable("OASIS_HOLONET_SANDBOX_URL", "http://127.0.0.1:1");
        IsNotEnabled(await Controller().GetData());
    }

    [Fact]
    public async Task StartsTheSharedConductorFirstAndReleasesIt()
    {
        TurnOn(FreePort());
        var starts = 0;
        using var conductor = HoloOasisOnDemand.Current = new HoloOasisOnDemand(_ => { starts++; return Task.CompletedTask; }, () => Task.CompletedTask, TimeSpan.FromMinutes(10), log: _ => { });
        Assert.Equal(503, Assert.IsType<ObjectResult>(await Controller().GetBoard()).StatusCode);      // the conductor is up, the sandbox beside it is not
        Assert.Equal(1, starts);
        Assert.Contains("\"activeRequests\":0", System.Text.Json.JsonSerializer.Serialize(conductor.Status()));
        HoloOasisOnDemand.Current = new HoloOasisOnDemand(_ => throw new TimeoutException("no cell"), () => Task.CompletedTask, TimeSpan.FromMinutes(10), log: _ => { });
        Assert.Equal(503, Assert.IsType<ObjectResult>(await Controller().GetBoard()).StatusCode);
    }

    [Fact]
    public async Task AskingForTheStatusStartsNothing()
    {
        TurnOn(FreePort());
        var starts = 0;
        using var conductor = HoloOasisOnDemand.Current = new HoloOasisOnDemand(_ => { starts++; return Task.CompletedTask; }, () => Task.CompletedTask, TimeSpan.FromMinutes(10), log: _ => { });
        var answer = Assert.IsType<OkObjectResult>(await Controller().GetStatus());
        Assert.Contains("\"ready\":false,\"state\":\"stopped\",\"expectedSeconds\":null", System.Text.Json.JsonSerializer.Serialize(answer.Value));
        Assert.Equal(0, starts);
    }

    [Theory]
    [InlineData("hello", true)]
    [InlineData("something else", false)]
    public void ARecordIsOnlyTheSameWhenWeb4ReadTheSameText(string read, bool same)
    {
        var id = Guid.NewGuid();
        var saved = System.Text.Json.JsonSerializer.SerializeToElement(new { id = id.ToString(), text = "hello", actionHash = "uhCkk" });
        var result = System.Text.Json.JsonDocument.Parse(HoloNETSandboxController.RecordAnswer(saved, id, "name", read, 1.26)).RootElement.GetProperty("result");
        Assert.Equal(same, result.GetProperty("same").GetBoolean());
        Assert.Equal(read, result.GetProperty("readWithWEB4").GetProperty("text").GetString());
    }

    [Fact]
    public async Task AStoppedSandboxIsAPlainErrorNotAnException()
    {
        TurnOn(FreePort());
        Assert.Equal(503, Assert.IsType<ObjectResult>(await Controller().GetBoard()).StatusCode);
    }

    [Fact]
    public async Task PassesOnWhoTheVisitorIsAndReturnsTheSandboxsOwnAnswer()
    {
        int port = FreePort();
        TurnOn(port);
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var answering = Task.Run(async () =>
        {
            var call = await listener.GetContextAsync();
            var seen = (call.Request.HttpMethod, call.Request.RawUrl, Token: call.Request.Headers["X-Sandbox-Token"],
                Visitor: call.Request.Headers["X-Sandbox-Visitor"], Address: call.Request.Headers["X-Sandbox-Address"],
                Body: await new System.IO.StreamReader(call.Request.InputStream).ReadToEndAsync());
            call.Response.StatusCode = 400;
            await call.Response.OutputStream.WriteAsync("{\"isError\":true}"u8.ToArray());
            call.Response.Close();
            return seen;
        });
        var result = Assert.IsType<ContentResult>(await Controller().SaveData("../board", new HoloNETSandboxValue("hi")));
        var request = await answering;
        Assert.Equal((400, "{\"isError\":true}"), (result.StatusCode, result.Content));
        Assert.Equal(("PUT", "/api/sandbox/holonet/data/..%2Fboard"), (request.HttpMethod, request.RawUrl));
        Assert.Equal(("secret", visitor.ToString("N"), "203.0.113.7"), (request.Token, request.Visitor, request.Address));
        Assert.Contains("\"hi\"", request.Body);
    }

    [Fact]
    public void EveryOperationExceptStatusNeedsASignedInVisitor()
    {
        var actions = typeof(HoloNETSandboxController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.Equal(new[] { "GetStatus" }, actions.Where(a => a.GetCustomAttribute<AuthorizeAttribute>() == null).Select(a => a.Name));
    }
}
