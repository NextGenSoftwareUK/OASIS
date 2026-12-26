using System;
using System.Net.Http;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class OutboundTlsValidationTests
{
    [Fact]
    public void TelegramHandlerUsesNormalCertificateValidation()
    {
        using HttpClientHandler handler = TelegramBotService.CreateHandler();

        Assert.Null(handler.ServerCertificateCustomValidationCallback);
    }

    [Theory]
    [InlineData("https://localhost.example.net")]
    [InlineData("https://api.example.net/?localhost")]
    [InlineData("https://api.example.net/127.0.0.1")]
    [InlineData("https://127.0.0.1.example.net")]
    [InlineData("https://api.example.net")]
    public void NftHandlerKeepsValidationOnForNonLoopbackHosts(string baseUrl)
    {
        using HttpClientHandler handler = NFTService.CreateHandler(baseUrl);

        Assert.Null(handler.ServerCertificateCustomValidationCallback);
    }

    [Theory]
    [InlineData("https://127.0.0.1:5001")]
    [InlineData("https://localhost:5001")]
    public void NftHandlerRelaxesValidationOnlyForLoopbackHosts(string baseUrl)
    {
        using HttpClientHandler handler = NFTService.CreateHandler(baseUrl);

        Assert.NotNull(handler.ServerCertificateCustomValidationCallback);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("")]
    public void NftHandlerKeepsValidationOnForUnparseableUrls(string baseUrl)
    {
        using HttpClientHandler handler = NFTService.CreateHandler(baseUrl);

        Assert.Null(handler.ServerCertificateCustomValidationCallback);
    }
}
