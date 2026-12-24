using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>A private key is sent in the request body, never in the URL, where access logs, proxies and browser
/// history keep it.</summary>
public sealed class KeysWifRouteTests
{
    [Theory]
    [InlineData(nameof(KeysController.GetPrivateWif), "get-private-wifi", typeof(PrivateWifRequest))]
    [InlineData(nameof(KeysController.DecodePrivateWif), "decode-private-wif", typeof(DecodePrivateWifRequest))]
    [InlineData(nameof(KeysController.EncodeSignature), "encode-signature", typeof(EncodeSignatureRequest))]
    public void Private_key_routes_take_the_key_in_the_body(string action, string template, Type body)
    {
        MethodInfo method = typeof(KeysController).GetMethod(action)!;

        var route = method.GetCustomAttributes<HttpMethodAttribute>().Single();
        Assert.Equal(template, route.Template);
        Assert.DoesNotContain("{", route.Template);

        var parameter = Assert.Single(method.GetParameters());
        Assert.Equal(body, parameter.ParameterType);
        Assert.NotNull(parameter.GetCustomAttribute<FromBodyAttribute>());
    }

    [Fact]
    public void A_missing_key_is_refused_before_any_key_work()
    {
        var controller = new KeysController();

        Assert.True(controller.GetPrivateWif(null!).IsError);
        Assert.True(controller.GetPrivateWif(new PrivateWifRequest()).IsError);
        Assert.True(controller.DecodePrivateWif(null!).IsError);
        Assert.True(controller.DecodePrivateWif(new DecodePrivateWifRequest { Data = " " }).IsError);
    }

    [Fact]
    public async Task A_sign_in_token_is_taken_from_the_body()
    {
        var actions = typeof(AvatarAuthController).GetMethods().Where(m => m.Name == nameof(AvatarAuthController.AuthenticateToken)).ToArray();

        Assert.Equal(2, actions.Length);
        foreach (var action in actions)
        {
            Assert.DoesNotContain("{JWTToken}", action.GetCustomAttribute<HttpPostAttribute>()!.Template!, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(action.GetParameters()[0].GetCustomAttribute<FromBodyAttribute>());
        }

        var controller = new AvatarAuthController(null!, null!, null!);
        Assert.True((await controller.AuthenticateToken(null!)).Result.IsError);
        Assert.True(new KeysController().EncodeSignature(null!).IsError);
    }
}
