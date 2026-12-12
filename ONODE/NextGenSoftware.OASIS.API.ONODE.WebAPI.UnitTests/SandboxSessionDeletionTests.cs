using System.Reflection;
using System.Threading.Tasks;
using Xunit;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>DELETE api/sandbox/session: signed-in only, takes no target (it is always the caller), refused when the sandbox is off.</summary>
[Collection("COSMIC hosted global state")] // reads the sandbox switch from the process-wide DNA
public sealed class SandboxSessionDeletionTests
{
    private static MethodInfo Action => typeof(SandboxController).GetMethod(nameof(SandboxController.DeleteSession))!;

    [Fact]
    public void RequiresSignInAndAcceptsNoTargetId()
    {
        Assert.Contains(Action.GetCustomAttributes(), attribute => attribute.GetType().Name == "AuthorizeAttribute");
        Assert.Equal("session", Action.GetCustomAttribute<HttpDeleteAttribute>()!.Template);
        Assert.Empty(Action.GetParameters());
    }

    [Fact]
    public async Task IsNotFoundWhenTheSandboxIsOff()
    {
        var response = await new SandboxController(null!).DeleteSession();

        Assert.IsType<NotFoundResult>(response.Result);
    }
}
