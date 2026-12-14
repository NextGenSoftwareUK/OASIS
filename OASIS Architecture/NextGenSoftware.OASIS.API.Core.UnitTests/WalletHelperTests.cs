using System.Net.Http;
using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Helpers;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>WalletHelper resolves a provider address only from the avatar's own stored wallets. It has no
/// HTTP client, no outside host and no fallback chain.</summary>
public sealed class WalletHelperTests
{
    [Fact]
    public void WalletHelperHasNoHttpClientDependency()
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var methods = typeof(WalletHelper).GetMethods(all);
        Assert.NotEmpty(methods);
        foreach (var method in methods)
        {
            Assert.DoesNotContain(method.GetParameters(), p => typeof(HttpClient).IsAssignableFrom(p.ParameterType));
            Assert.False(typeof(HttpClient).IsAssignableFrom(method.ReturnType));
            Assert.DoesNotContain(method.GetMethodBody()?.LocalVariables ?? [], v => typeof(HttpClient).IsAssignableFrom(v.LocalType));
        }
        Assert.Empty(typeof(WalletHelper).GetFields(all).Where(f => typeof(HttpClient).IsAssignableFrom(f.FieldType)));
    }

    [Fact]
    public void WalletHelperOffersNoOverloadThatAcceptsAnHttpClient()
    {
        foreach (var name in new[] { "GetWalletAddressForAvatarAsync", "GetWalletAddressForAvatarByUsernameAsync", "GetWalletAddressForAvatarByEmailAsync" })
            Assert.All(typeof(WalletHelper).GetMethods().Where(m => m.Name == name),
                m => Assert.DoesNotContain(m.GetParameters(), p => p.ParameterType == typeof(HttpClient)));
    }
}
