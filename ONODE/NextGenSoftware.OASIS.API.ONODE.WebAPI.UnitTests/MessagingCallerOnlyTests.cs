using Grpc.Core;
using HotChocolate;
using HotChocolate.Execution;
using HotChocolate.Types;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Messaging operations act as the authenticated caller on every transport. REST takes the caller from the token;
/// gRPC and GraphQL must not accept an avatar argument either, so a signed-in avatar (a Wizard, who is the only one
/// the gRPC and GraphQL surfaces admit) cannot read, mark or publish for another avatar. There is no separate admin
/// path: acting for someone else is refused by there being no way to say so.
/// </summary>
public class MessagingCallerOnlyTests
{
    private static readonly string[] GrpcMethods =
        { "GetMessages", "GetConversation", "GetNotifications", "MarkMessagesAsRead", "MarkNotificationsAsRead", "PublishDeviceKey", "RevokeDeviceKey" };

    [Theory]
    [InlineData(typeof(GetMessagesRequest))]
    [InlineData(typeof(GetConversationRequest))]
    [InlineData(typeof(GetNotificationsRequest))]
    [InlineData(typeof(MarkMessagesAsReadRequest))]
    [InlineData(typeof(MarkNotificationsAsReadRequest))]
    [InlineData(typeof(PublishDeviceKeyGrpcRequest))]
    [InlineData(typeof(RevokeDeviceKeyRequest))]
    public void GrpcRequestsHaveNoAvatarField_AndItsNumberAndNameAreReserved(Type request)
    {
        var descriptor = (Google.Protobuf.Reflection.MessageDescriptor)request.GetProperty("Descriptor")!.GetValue(null)!;

        Assert.Null(descriptor.FindFieldByName("avatar_id"));
        Assert.Null(descriptor.FindFieldByNumber(1));
        Assert.DoesNotContain(descriptor.Fields.InDeclarationOrder(), f => f.Name.Contains("avatar_id") && f.Name != "other_avatar_id");
    }

    [Theory]
    [InlineData(typeof(GetActiveChatSessionsRequest), "avatar_id", 1)]
    [InlineData(typeof(GetChatStatsRequest), "avatar_id", 1)]
    [InlineData(typeof(EndChatSessionRequest), "ended_by_id", 2)]
    public void GrpcChatRequestsHaveNoActingAvatarField(Type request, string name, int number)
    {
        var descriptor = (Google.Protobuf.Reflection.MessageDescriptor)request.GetProperty("Descriptor")!.GetValue(null)!;

        Assert.Null(descriptor.FindFieldByName(name));
        Assert.Null(descriptor.FindFieldByNumber(number));
    }

    [Fact]
    public async Task GrpcChatCallsWithoutAnAuthenticatedAvatarAreRefused_WhateverTheRequestHolds()
    {
        var service = new ChatGrpcService();
        var anonymous = new TestCallContext("/oasis.web4.ChatService/X", new DefaultHttpContext());

        var calls = new (bool IsError, string Message)[]
        {
            Pair(await service.GetActiveChatSessions(new GetActiveChatSessionsRequest(), anonymous)),
            Pair(await service.GetChatHistory(new GetChatHistoryRequest { SessionId = "s" }, anonymous)),
            Pair(await service.GetChatStats(new GetChatStatsRequest(), anonymous)),
            Pair(await service.StartChatSession(new StartChatSessionRequest { ParticipantIds = { Guid.NewGuid().ToString() } }, anonymous)),
            Pair(await service.EndChatSession(new EndChatSessionRequest { SessionId = "s" }, anonymous)),
        };

        Assert.All(calls, c =>
        {
            Assert.True(c.IsError);
            Assert.Contains("authenticated request avatar", c.Message, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static (bool, string) Pair(JsonResponse r) => (r.IsError, r.Message);
    private static (bool, string) Pair(StringResponse r) => (r.IsError, r.Message);
    private static (bool, string) Pair(OASISGrpcResponse r) => (r.IsError, r.Message);

    [Fact]
    public async Task GrpcStartChatSession_RefusesASessionTheCallerIsNotIn()
    {
        var http = new DefaultHttpContext();
        http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard) };

        var response = await new ChatGrpcService().StartChatSession(
            new StartChatSessionRequest { ParticipantIds = { Guid.NewGuid().ToString(), Guid.NewGuid().ToString() } },
            new TestCallContext("/oasis.web4.ChatService/StartChatSession", http));

        Assert.True(response.IsError);
        Assert.Contains("must be a participant", response.Message);
    }

    [Fact]
    public void ChatParticipants_PutTheCallerFirstAndRefuseASessionWithoutThem()
    {
        var caller = Guid.NewGuid();
        var other = Guid.NewGuid();
        var ids = new List<Guid> { other, caller };

        Assert.True(NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.ChatParticipants.TryPutCallerFirst(ids, caller));
        Assert.Equal(new[] { caller, other }, ids);
        Assert.False(NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.ChatParticipants.TryPutCallerFirst(new List<Guid> { other }, caller));
        Assert.False(NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.ChatParticipants.TryPutCallerFirst(null!, caller));
    }

    [Fact]
    public void GrpcDeviceKeyLookupStillNamesTheAvatarWhoseKeysAreWanted()
    {
        Assert.NotNull(GetDeviceKeysRequest.Descriptor.FindFieldByName("avatar_id"));
    }

    [Theory]
    [MemberData(nameof(CallerBoundCalls))]
    public async Task GrpcCallsWithoutAnAuthenticatedAvatarAreRefused_WhateverTheRequestHolds(string method, Func<MessagingGrpcService, ServerCallContext, Task<object>> call)
    {
        var service = new MessagingGrpcService();
        var anonymous = new TestCallContext("/oasis.web4.MessagingService/" + method, new DefaultHttpContext());

        var response = await call(service, anonymous);

        var (isError, message) = response switch
        {
            JsonResponse json => (json.IsError, json.Message),
            OASISGrpcResponse plain => (plain.IsError, plain.Message),
            _ => throw new InvalidOperationException()
        };
        Assert.True(isError);
        Assert.Contains("authenticated request avatar", message, StringComparison.OrdinalIgnoreCase);
    }

    public static IEnumerable<object[]> CallerBoundCalls()
    {
        var device = Guid.NewGuid().ToString();
        yield return new object[] { "GetMessages", (Func<MessagingGrpcService, ServerCallContext, Task<object>>)(async (s, c) => await s.GetMessages(new GetMessagesRequest { Limit = 5 }, c)) };
        yield return new object[] { "GetConversation", (Func<MessagingGrpcService, ServerCallContext, Task<object>>)(async (s, c) => await s.GetConversation(new GetConversationRequest { OtherAvatarId = Guid.NewGuid().ToString() }, c)) };
        yield return new object[] { "GetNotifications", (Func<MessagingGrpcService, ServerCallContext, Task<object>>)(async (s, c) => await s.GetNotifications(new GetNotificationsRequest { Limit = 5 }, c)) };
        yield return new object[] { "MarkMessagesAsRead", (Func<MessagingGrpcService, ServerCallContext, Task<object>>)(async (s, c) => await s.MarkMessagesAsRead(new MarkMessagesAsReadRequest { MessageIds = { Guid.NewGuid().ToString() } }, c)) };
        yield return new object[] { "MarkNotificationsAsRead", (Func<MessagingGrpcService, ServerCallContext, Task<object>>)(async (s, c) => await s.MarkNotificationsAsRead(new MarkNotificationsAsReadRequest { NotificationIds = { Guid.NewGuid().ToString() } }, c)) };
        yield return new object[] { "PublishDeviceKey", (Func<MessagingGrpcService, ServerCallContext, Task<object>>)(async (s, c) => await s.PublishDeviceKey(new PublishDeviceKeyGrpcRequest { DeviceId = device, PublicKey = "k" }, c)) };
        yield return new object[] { "RevokeDeviceKey", (Func<MessagingGrpcService, ServerCallContext, Task<object>>)(async (s, c) => await s.RevokeDeviceKey(new RevokeDeviceKeyRequest { DeviceId = device }, c)) };
    }

    [Theory]
    [InlineData(AvatarType.User)]
    [InlineData(AvatarType.System)]
    public async Task GrpcMessagingMethods_RefuseAnAvatarThatIsNotAWizard(AvatarType type)
    {
        var http = new DefaultHttpContext();
        http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(type) };
        var interceptor = new OASISGrpcAuthorizationInterceptor();

        var chat = new[] { "ChatService/GetActiveChatSessions", "ChatService/GetChatHistory", "ChatService/GetChatStats", "ChatService/StartChatSession", "ChatService/EndChatSession" };
        foreach (var method in GrpcMethods.Select(m => "MessagingService/" + m).Concat(chat))
        {
            var reached = false;
            var refused = await Assert.ThrowsAsync<RpcException>(() => interceptor.UnaryServerHandler<object, object>(
                new object(), new TestCallContext("/oasis.web4." + method, http),
                (_, _) => { reached = true; return Task.FromResult(new object()); }));
            Assert.Equal(StatusCode.PermissionDenied, refused.StatusCode);
            Assert.False(reached, method);
        }
    }

    [Fact]
    public async Task GraphQlMessagingOperationsHaveNoAvatarArgument()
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

        static string[] Args(HotChocolate.Types.IObjectTypeDefinition type, string field) =>
            type.Fields[field].Arguments.Select(a => (string)a.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        Assert.Equal(new[] { "messageIds" }, Args(schema.MutationType!, "markMessagesAsRead"));
        Assert.Equal(new[] { "notificationIds" }, Args(schema.MutationType!, "markNotificationsAsRead"));
        Assert.Equal(new[] { "deviceId", "publicKey" }, Args(schema.MutationType!, "publishDeviceKey"));
        Assert.Equal(new[] { "deviceId" }, Args(schema.MutationType!, "revokeDeviceKey"));
        Assert.Equal(new[] { "limit", "offset" }, Args(schema.QueryType, "messages"));
        Assert.Equal(new[] { "limit", "offset" }, Args(schema.QueryType, "notifications"));
        Assert.Equal(new[] { "limit", "offset", "otherAvatarId" }, Args(schema.QueryType, "conversation"));
        Assert.Equal(new[] { "avatarId" }, Args(schema.QueryType, "deviceKeys"));
        Assert.Empty(Args(schema.QueryType, "activeChatSessions"));
        Assert.Empty(Args(schema.QueryType, "chatStats"));
        Assert.Equal(new[] { "limit", "offset", "sessionId" }, Args(schema.QueryType, "chatHistory"));
        Assert.Equal(new[] { "sessionId" }, Args(schema.MutationType!, "endChatSession"));
        Assert.Equal(new[] { "participantIds", "sessionName" }, Args(schema.MutationType!, "startChatSession"));
    }

    [Theory]
    [InlineData("MarkMessagesAsRead")]
    [InlineData("MarkNotificationsAsRead")]
    [InlineData("PublishDeviceKey")]
    [InlineData("RevokeDeviceKey")]
    [InlineData("GetMessages")]
    [InlineData("GetNotifications")]
    [InlineData("GetConversation")]
    [InlineData("GetActiveSessions")]
    [InlineData("EndChatSession")]
    [InlineData("GetChatHistory")]
    [InlineData("StartNewChatSession")]
    public void RestActionsTakeTheCallerFromTheTokenAndHaveNoAvatarParameter(string action)
    {
        var methods = typeof(MessagingController).GetMethods().Concat(typeof(ChatController).GetMethods()).Where(m => m.Name == action).ToList();

        Assert.NotEmpty(methods);
        Assert.All(methods, m => Assert.DoesNotContain(m.GetParameters(),
            p => p.Name!.Equals("avatarId", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("fromAvatarId", StringComparison.OrdinalIgnoreCase)));
        Assert.All(methods, m => Assert.Contains(m.GetCustomAttributes(true), a => a.GetType().Name == "AuthorizeAttribute"));
    }

    [Fact]
    public void ANonWizardIsNotAdmittedToAnyGrpcOrGraphQlMessagingOperation()
    {
        var http = new DefaultHttpContext();
        http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User) };

        Assert.Equal(ApiSurfaceAuthorization.Decision.Forbidden, ApiSurfaceAuthorization.RequireWizard(http));
        foreach (var method in GrpcMethods)
        {
            Assert.DoesNotContain("/oasis.web4.MessagingService/" + method, ApiSurfaceAuthorization.AvatarGrpcMethods);
            Assert.DoesNotContain("/oasis.web4.MessagingService/" + method, ApiSurfaceAuthorization.PublicGrpcMethods);
        }
        foreach (var field in new[] { "markMessagesAsRead", "publishDeviceKey", "revokeDeviceKey", "messages", "conversation", "notifications", "markNotificationsAsRead" })
        {
            Assert.DoesNotContain(field, ApiSurfaceAuthorization.AvatarGraphQLRootFields);
            Assert.DoesNotContain(field, ApiSurfaceAuthorization.PublicGraphQLRootFields);
        }
    }

    internal sealed class TestCallContext : ServerCallContext
    {
        private readonly string _method;
        private readonly Dictionary<object, object> _state = new();

        public TestCallContext(string method, HttpContext http)
        {
            _method = method;
            _state["__HttpContext"] = http;
        }

        protected override string MethodCore => _method;
        protected override string HostCore => "localhost";
        protected override string PeerCore => "test";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
        protected override IDictionary<object, object> UserStateCore => _state;
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotSupportedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }
}
