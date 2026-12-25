using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Founders;
using NextGenSoftware.OASIS.Common;
using Xunit;
using BootLoader = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>The status the Founders shop acts on: 400 means the sale is wrong, 503 means send it again.</summary>
[Collection("Api key gate DNA")]
public sealed class FounderSaleStatusTests : IDisposable
{
    private const string ShopKey = "test-shop-key-0123456789-0123456789";
    private const string Mint = "So11111111111111111111111111111111111111112";

    private readonly NextGenSoftware.OASIS.API.DNA.OASISDNA? saved = BootLoader.OASISDNA;

    public FounderSaleStatusTests()
    {
        var dna = new NextGenSoftware.OASIS.API.DNA.OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { SubscriptionConfig = new() }
        };
        dna.OASIS.SubscriptionConfig.MintLimits = new() { Founders = new() { Enabled = true, ShopKey = ShopKey } };
        BootLoader.OASISDNA = dna;
    }

    public void Dispose() => BootLoader.OASISDNA = saved!;

    /// <summary>A store that fails, or answers as if the mint address were already recorded for another order.</summary>
    private sealed class Records(bool fails) : IFounderRecords
    {
        public Task<OASISResult<TResult>> UpdateAsync<TRecord, TResult>(string kind, string key,
            Func<TRecord, (TRecord Save, OASISResult<TResult> Answer)> decide) where TRecord : class
            => Task.FromResult(fails
                ? new OASISResult<TResult> { IsError = true, Message = "The store is down." }
                : decide((TRecord)(object)new FounderNft { MintAddress = Mint, OrderId = "another-order", Network = "mainnet" }).Answer);
    }

    private sealed class NoChain : INftOwners
    {
        public Task<string> OwnerOfAsync(string mintAddress) => throw new InvalidOperationException("A sale never asks the chain.");
    }

    [Theory]
    [InlineData(true, StatusCodes.Status503ServiceUnavailable)]
    [InlineData(false, StatusCodes.Status400BadRequest)]
    public async Task ASaleThatCouldNotBeStoredIsRetriedAndAWrongOneIsNot(bool storeFails, int status)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers["X-OASIS-Shop-Key"] = ShopKey;
        var controller = new FoundersController(new FounderHoldings(new Records(storeFails), new NoChain()))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        var result = await controller.RecordSale(new FounderSaleRequest("order-1", Mint, "genesis", "mainnet"));

        result.IsError.Should().BeTrue();
        http.Response.StatusCode.Should().Be(status);
    }
}
