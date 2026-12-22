using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using NextGenSoftware.OASIS.API.HostMiddleware;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>The shared API key gate accepts exactly one header equal to the configured key, byte for byte.</summary>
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
}
