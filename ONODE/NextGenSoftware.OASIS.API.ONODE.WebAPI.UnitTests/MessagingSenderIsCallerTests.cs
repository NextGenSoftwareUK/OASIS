using HotChocolate;
using HotChocolate.Execution;
using HotChocolate.Types;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The sender of a message is always the authenticated caller. No transport may carry a field that names another
/// sender: REST takes the caller from the token, and gRPC and GraphQL must not accept one either.
/// </summary>
public class MessagingSenderIsCallerTests
{
    [Fact]
    public void GrpcSendRequestsHaveNoSenderField()
    {
        Assert.Null(SendMessageRequest.Descriptor.FindFieldByName("from_avatar_id"));
        Assert.Null(SendMessageRequest.Descriptor.FindFieldByNumber(1));
        Assert.Null(SendChatMessageRequest.Descriptor.FindFieldByName("sender_id"));
        Assert.Null(SendChatMessageRequest.Descriptor.FindFieldByNumber(2));
        Assert.NotNull(SendMessageRequest.Descriptor.FindFieldByName("to_avatar_id"));
        Assert.NotNull(SendChatMessageRequest.Descriptor.FindFieldByName("session_id"));
    }

    [Fact]
    public async Task GraphQlSendMutationsHaveNoSenderArgument()
    {
        var services = new ServiceCollection();
        services.AddHttpContextAccessor();
        services.AddGraphQLServer()
            .DisableIntrospection(false)
            .AddType(new AnyType("JSON"))
            .BindRuntimeType<Dictionary<string, object>>("JSON")
            .AddQueryType<Query>()
            .AddMutationType<Mutation>()
            .AddType<GraphQL.Types.AvatarType>()
            .AddType<GraphQL.Types.HolonType>()
            .AddOasisDataTypes()
            .TryAddTypeInterceptor<OASISMethodFieldTypeInterceptor>();
        await using var provider = services.BuildServiceProvider();
        var schema = (await provider.GetRequiredService<IRequestExecutorProvider>().GetExecutorAsync()).Schema;

        var send = schema.MutationType!.Fields["sendMessage"].Arguments.Select(a => a.Name).ToArray();
        var chat = schema.MutationType.Fields["sendChatMessage"].Arguments.Select(a => a.Name).ToArray();

        Assert.Equal(new[] { "content", "toAvatarId" }, send.OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(new[] { "message", "sessionId" }, chat.OrderBy(n => n, StringComparer.Ordinal));
    }
}
