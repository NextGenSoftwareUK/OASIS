using System;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>Reading a private key, deleting an account and changing how one signs in need a recent sign-in.</summary>
public class RecentSignInTests
{
    private static ClaimsPrincipal SignedIn(TimeSpan ago)
        => new(new ClaimsIdentity(new[] { new Claim("auth_time", DateTimeOffset.UtcNow.Subtract(ago).ToUnixTimeSeconds().ToString()) }, "test"));

    [Fact]
    public void OnlyARecentSignInCounts()
    {
        Assert.True(RequireRecentSignInAttribute.IsRecent(SignedIn(TimeSpan.FromMinutes(1))));
        Assert.False(RequireRecentSignInAttribute.IsRecent(SignedIn(TimeSpan.FromMinutes(11))));
        Assert.False(RequireRecentSignInAttribute.IsRecent(new ClaimsPrincipal(new ClaimsIdentity("test"))));
        Assert.False(RequireRecentSignInAttribute.IsRecent(null));
    }

    [Theory]
    [InlineData(typeof(AvatarKeyController), "GetProviderPrivateKeysById", 1)]
    [InlineData(typeof(AvatarKeyController), "GetProviderPrivateKeysByUsername", 1)]
    [InlineData(typeof(KeysController), "GetProviderPrivateKeyForAvatarById", 1)]
    [InlineData(typeof(KeysController), "GetProviderPrivateKeyForAvatarByUsername", 1)]
    [InlineData(typeof(KeysController), "GetAllProviderPrivateKeysForAvatarById", 1)]
    [InlineData(typeof(KeysController), "GetAllProviderPrivateKeysForAvatarByUsername", 1)]
    [InlineData(typeof(AvatarProfileController), "Delete", 2)]
    [InlineData(typeof(AvatarProfileController), "DeleteByUsername", 2)]
    [InlineData(typeof(AvatarProfileController), "DeleteByEmail", 2)]
    public void TheRouteRequiresIt(Type controller, string action, int overloads)
    {
        var actions = controller.GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.Name == action).ToList();
        Assert.Equal(overloads, actions.Count);
        Assert.All(actions, m => Assert.NotNull(m.GetCustomAttribute<RequireRecentSignInAttribute>()));
    }

    [Fact]
    public void EveryRouteThatReturnsAPrivateKeyRequiresIt()
    {
        var unguarded = typeof(KeysController).Assembly.GetTypes().Where(t => t.Name.EndsWith("Controller"))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().Any())
            .Where(m => m.Name.StartsWith("Get") && m.Name.Contains("PrivateKey"))
            .Where(m => m.GetCustomAttribute<RequireRecentSignInAttribute>() == null)
            .Select(m => m.DeclaringType!.Name + "." + m.Name).ToList();
        Assert.Empty(unguarded);
    }

    [Fact]
    public void OnlyAChangedEmailPasswordOrDidNeedsIt()
    {
        var stored = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Email = "holder@example.invalid", DID = "did:one", DIDPublicKey = "key-one" };
        bool Changes(UpdateRequest update) => AvatarProfileController.ChangesSignInDetails(stored, update);

        Assert.False(Changes(new UpdateRequest { FirstName = "New", Email = "Holder@example.invalid", DIDPublicKey = "key-one" }));
        Assert.True(Changes(new UpdateRequest { Email = "other@example.invalid" }));
        Assert.True(Changes(new UpdateRequest { Password = "a-new-password" }));
        Assert.True(Changes(new UpdateRequest { DID = "did:two" }));
        Assert.True(Changes(new UpdateRequest { DIDPublicKey = "key-two" }));
    }
}
