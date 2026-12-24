using System.Reflection;
using System.Text.Json;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Bridge orders are placed for the signed-in avatar on every surface, a refused order carries the bridge's error code, and the read
/// routes report what is true. The controller, GraphQL and gRPC code run over the real BridgeManager.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class BridgeOrderCallerTests : IDisposable
{
    private static readonly FieldInfo BridgeManagerInstance = typeof(BridgeManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? _previous = BridgeManagerInstance.GetValue(null);
    private readonly NFTTestWorld _world = new();
    private readonly Guid _caller = Guid.NewGuid();

    // A well-formed order without a proof of its source transaction, so the bridge itself refuses it.
    private const string Destination = "account_tdx_2_12yqsyqcyq5rqwzqfpg9scrgwpugpzysnzs23v9ccrydpk8qaxs7jyz";
    private const string Refusal = "BRIDGE_PROOF_REQUIRED";

    public BridgeOrderCallerTests()
    {
        // The two chains of the orders below, which cannot bridge because neither proves its transactions.
        var chains = new ProviderManager(null, _world.Dna);
        foreach (var type in new[] { ProviderType.SolanaOASIS, ProviderType.RadixOASIS })
        {
            var chain = new Mock<IOASISBlockchainStorageProvider>();
            chain.SetupAllProperties();
            chain.Object.ProviderType = new EnumValue<ProviderType>(type);
            chain.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
            chain.Object.ProviderName = $"bridge-order-{type}";
            Assert.True(chains.RegisterProvider(chain.Object));
        }

        BridgeManagerInstance.SetValue(null, new BridgeManager(_world.Provider, _world.Dna, chains));
    }

    public void Dispose()
    {
        BridgeManagerInstance.SetValue(null, _previous);
        _world.Dispose();
    }

    private DefaultHttpContext SignedIn(bool testData = false)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["OASIS:UseTestDataWhenLiveDataNotAvailable"] = testData.ToString() }).Build()).BuildServiceProvider()
        };
        http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = _caller, Username = "caller", AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
        return http;
    }

    private BridgeController Controller(bool testData = false) => new(NullLogger<BridgeController>.Instance)
    {
        ControllerContext = new ControllerContext { HttpContext = SignedIn(testData) }
    };

    private static CreateBridgeOrderRequest OrderFor(Guid avatarId) => new()
    {
        FromToken = "SOL", ToToken = "XRD", Amount = 1, FromAddress = "from", DestinationAddress = Destination, UserId = avatarId
    };

    private static JsonElement Body(IActionResult result) => JsonSerializer.SerializeToElement(((ObjectResult)result).Value);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_rest_order_is_placed_for_the_signed_in_avatar_and_its_refusal_carries_a_code(bool isPrivate)
    {
        var request = OrderFor(Guid.NewGuid());

        var response = isPrivate ? await Controller().CreatePrivateOrder(request) : await Controller().CreateOrder(request);

        Assert.Equal(_caller, request.UserId);
        Assert.IsType<BadRequestObjectResult>(response);
        Assert.Equal(Refusal, Body(response).GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task A_viewing_key_is_recorded_for_the_signed_in_avatar()
    {
        var entry = new ViewingKeyAuditEntry { TransactionId = "tx", ViewingKey = "view", UserId = Guid.NewGuid() };

        await Controller().RecordViewingKey(entry);

        Assert.Equal(_caller, entry.UserId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_order_that_does_not_exist_is_never_reported_as_pending(bool testData)
    {
        var response = await Controller(testData).CheckOrderBalance(Guid.NewGuid());

        Assert.IsType<NotFoundObjectResult>(response);
    }

    [Fact]
    public void A_network_whose_orders_would_be_refused_is_not_reported_as_active()
    {
        var networks = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(Controller().GetSupportedNetworks()).Value);

        Assert.Equal(8, networks.GetArrayLength());
        Assert.All(networks.EnumerateArray(), network => Assert.Equal("unavailable", network.GetProperty("status").GetString()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_graphql_order_is_an_error_with_the_bridge_code(bool isPrivate)
    {
        var accessor = new HttpContextAccessor { HttpContext = SignedIn() };

        var refused = await Assert.ThrowsAsync<GraphQLException>(() => isPrivate
            ? new Mutation().CreatePrivateBridgeOrder(accessor, "SOL", "XRD", 1, "from", Destination)
            : new Mutation().CreateBridgeOrder(accessor, "SOL", "XRD", 1, "from", Destination));

        Assert.Equal(Refusal, Assert.Single(refused.Errors).Code);
    }

    [Fact]
    public async Task A_graphql_order_without_a_signed_in_avatar_is_refused()
        => await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new Mutation().CreateBridgeOrder(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }, "SOL", "XRD", 1, "from", Destination));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_grpc_order_needs_a_signed_in_avatar_and_its_refusal_carries_a_code(bool isPrivate)
    {
        var request = new Grpc.CreateBridgeOrderRequest { FromToken = "SOL", ToToken = "XRD", Amount = 1, FromAddress = "from", DestinationAddress = Destination };
        var service = new BridgeGrpcService();
        Task<Grpc.JsonResponse> Place(HttpContext http)
        {
            var context = new MessagingCallerOnlyTests.TestCallContext("/oasis.web4.BridgeService/CreateBridgeOrder", http);
            return isPrivate ? service.CreatePrivateBridgeOrder(request, context) : service.CreateBridgeOrder(request, context);
        }

        var anonymous = await Place(new DefaultHttpContext());
        var refused = await Place(SignedIn());

        Assert.True(anonymous.IsError);
        Assert.Contains("authenticated request avatar", anonymous.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(refused.IsError);
        Assert.Equal(Refusal, JsonDocument.Parse(refused.Json).RootElement.GetProperty("ErrorCode").GetString());
    }
}
