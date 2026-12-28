using System;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using NextGenSoftware.OASIS.API.HostMiddleware;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The shared API key gate accepts exactly one header equal to the configured key, byte for byte, comparing fixed-size
/// digests. It reads a WebSocket upgrade from the request itself, and every host names its own rooted keyless paths.
/// </summary>
public class ApiKeyMiddlewareKeyTests
{
    private const string Key = "unit-test-api-key-1";

    private static bool Matches(params string[] headerValues)
    {
        var headers = new HeaderDictionary();
        if (headerValues.Length > 0)
            headers[ApiKeyMiddleware.HeaderName] = new StringValues(headerValues);
        return ApiKeyMiddleware.ProvidedKeyMatches(headers, Key);
    }

    [Fact]
    public void TheConfiguredKeyMatches() => Assert.True(Matches(Key));

    [Theory]
    [InlineData("unit-test-api-key-2")]   // same length, last byte differs
    [InlineData("xnit-test-api-key-1")]   // same length, first byte differs
    [InlineData("unit-test-api-key-")]    // a prefix
    [InlineData("unit-test-api-key-10")]  // longer
    [InlineData("UNIT-TEST-API-KEY-1")]   // case differs
    [InlineData("unit-test-api-key-1 ")]  // trailing space
    [InlineData("")]
    public void AnyOtherValueIsRefused(string provided) => Assert.False(Matches(provided));

    [Fact]
    public void AMissingHeaderIsRefused() => Assert.False(Matches());

    [Fact]
    public void TwoKeyHeadersAreRefusedEvenWhenOneIsRight() => Assert.False(Matches(Key, Key));

    [Fact]
    public void NonAsciiKeysAreComparedAsUtf8()
    {
        var headers = new HeaderDictionary { [ApiKeyMiddleware.HeaderName] = "clé-ключ-鍵" };
        Assert.True(ApiKeyMiddleware.ProvidedKeyMatches(headers, "clé-ключ-鍵"));
        Assert.False(ApiKeyMiddleware.ProvidedKeyMatches(headers, "cle-ключ-鍵"));
    }

    // The compare runs over digests of one fixed size, so the time it takes cannot show how long the key is.
    [Theory]
    [InlineData("")]
    [InlineData("k")]
    [InlineData("unit-test-api-key-1")]
    [InlineData("a-much-longer-key-that-runs-well-past-thirty-two-bytes-of-text-0123456789")]
    public void EveryKeyIsComparedAsADigestOfTheSameLength(string key)
    {
        Assert.Equal(32, ApiKeyMiddleware.KeyDigest(key).Length);
        Assert.Equal(ApiKeyMiddleware.KeyDigest(key), ApiKeyMiddleware.KeyDigest(key));
        Assert.NotEqual(ApiKeyMiddleware.KeyDigest(key), ApiKeyMiddleware.KeyDigest(key + "x"));
    }

    [Theory]
    [InlineData("GET", "Upgrade", "websocket", true)]
    [InlineData("GET", "keep-alive, Upgrade", "WebSocket", true)]
    [InlineData("GET", "Upgrade", "h2c", false)]
    [InlineData("GET", "keep-alive", "websocket", false)]
    [InlineData("GET", null, null, false)]
    [InlineData("POST", "Upgrade", "websocket", false)]
    public void AWebSocketUpgradeIsReadFromTheRequestHeaders(string method, string? connection, string? upgrade, bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        if (connection != null)
            context.Request.Headers.Connection = connection;
        if (upgrade != null)
            context.Request.Headers.Upgrade = upgrade;

        Assert.Equal(expected, ApiKeyMiddleware.IsWebSocketUpgrade(context.Request));
    }

    [Theory]
    [InlineData("websocket", true)]
    [InlineData("webtransport", false)]
    public void AnHttp2WebSocketConnectIsAnUpgrade(string protocol, bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Connect;
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpExtendedConnectFeature>(new ExtendedConnect(protocol));

        Assert.Equal(expected, ApiKeyMiddleware.IsWebSocketUpgrade(context.Request));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("/")]
    [InlineData("health")]
    [InlineData("/health ")]
    public void AHostsKeylessPathMustBeARootedPath(string path)
    {
        Assert.Throws<ArgumentException>(() => new ApiKeyGatePaths(path));
        Assert.Throws<ArgumentException>(() => new ApiKeyGatePaths("/health", keylessPaths: new[] { path }));
        Assert.Throws<ArgumentException>(() => new ApiKeyGatePaths("/health", webSocketPaths: new[] { path }));
    }

    [Fact]
    public void EveryHostMustNameItsKeylessPaths()
        => Assert.Throws<ArgumentNullException>(() => ApiKeyMiddleware.Use(new Microsoft.AspNetCore.Builder.ApplicationBuilder(new EmptyServices()), null!));

    private sealed class ExtendedConnect(string protocol) : Microsoft.AspNetCore.Http.Features.IHttpExtendedConnectFeature
    {
        public bool IsExtendedConnect => true;

        public string? Protocol => protocol;

        public System.Threading.Tasks.ValueTask<System.IO.Stream> AcceptAsync()
            => throw new InvalidOperationException("Only the request is read here.");
    }

    private sealed class EmptyServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    // The gate never opens because its key is missing: a required gate with no key stops the host.
    [Collection("Api key gate DNA")]
    public class RequiredGateWithoutAKey : IDisposable
    {
        private readonly bool _savedRequire;
        private readonly string? _savedKey;
        private readonly string? _savedEnvironment = Environment.GetEnvironmentVariable(ApiKeyMiddleware.KeyEnvironmentVariable);
        private readonly NextGenSoftware.OASIS.API.DNA.OASISDNA? _savedDna;

        public RequiredGateWithoutAKey()
        {
            _savedDna = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA;
            NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA ??= new NextGenSoftware.OASIS.API.DNA.OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy, Security = new NextGenSoftware.OASIS.API.DNA.SecuritySettings() }
            };
            var security = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA!.OASIS!.Security!;
            _savedRequire = security.RequireApiKey;
            _savedKey = security.ApiKey;
            Environment.SetEnvironmentVariable(ApiKeyMiddleware.KeyEnvironmentVariable, null);
        }

        public void Dispose()
        {
            var security = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA!.OASIS!.Security!;
            security.RequireApiKey = _savedRequire;
            security.ApiKey = _savedKey;
            Environment.SetEnvironmentVariable(ApiKeyMiddleware.KeyEnvironmentVariable, _savedEnvironment);
            if (_savedDna != null) NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA = _savedDna;
        }

        private static NextGenSoftware.OASIS.API.DNA.SecuritySettings Security => NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA!.OASIS!.Security!;

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ARequiredGateWithNoKeyRefusesToStart(string? key)
        {
            Security.RequireApiKey = true;
            Security.ApiKey = key;

            var failure = Assert.Throws<InvalidOperationException>(() => ApiKeyMiddleware.RequiredKey());
            Assert.Contains("RequireApiKey", failure.Message);
            Assert.Throws<InvalidOperationException>(() => ApiKeyMiddleware.Use(new Microsoft.AspNetCore.Builder.ApplicationBuilder(null!), new ApiKeyGatePaths("/health")));
        }

        [Fact]
        public void AGateThatIsNotRequiredNeedsNoKey()
        {
            Security.RequireApiKey = false;
            Security.ApiKey = null;

            Assert.Null(ApiKeyMiddleware.RequiredKey());
        }

        [Fact]
        public void ARequiredGateWithAKeyReturnsIt()
        {
            Security.RequireApiKey = true;
            Security.ApiKey = "configured-key";

            Assert.Equal("configured-key", ApiKeyMiddleware.RequiredKey());
        }
    }
}
