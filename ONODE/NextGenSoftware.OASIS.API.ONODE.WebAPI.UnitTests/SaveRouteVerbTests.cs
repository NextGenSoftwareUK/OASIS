using System;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class SaveRouteVerbTests
{
    // A GET can be sent by a link or an image tag, and its URL, with the value in it, ends up in logs and browser history.
    [Fact]
    public void Nothing_is_saved_by_a_get()
    {
        var saves = typeof(DataController).Assembly.GetTypes()
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type))
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .SelectMany(method => method.GetCustomAttributes<HttpGetAttribute>().Select(get => $"{method.DeclaringType.Name}: {get.Template}"))
            .Where(route => route.Contains(": save-", StringComparison.OrdinalIgnoreCase));

        Assert.Empty(saves);
    }

    [Theory]
    [InlineData(nameof(DataController.SaveFile), "save-file")]
    [InlineData(nameof(DataController.SaveData), "save-data")]
    public void Saving_is_a_post_with_a_body(string action, string route)
    {
        var method = Assert.Single(typeof(DataController).GetMethods(), candidate => candidate.Name == action);

        Assert.Equal(route, method.GetCustomAttribute<HttpPostAttribute>()?.Template);
    }
}
