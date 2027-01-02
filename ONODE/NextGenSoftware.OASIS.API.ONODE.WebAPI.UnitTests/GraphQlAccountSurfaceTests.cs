using System.Net;
using HotChocolate;
using HotChocolate.Execution;
using HotChocolate.Types;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Security.Mfa;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The WEB4 GraphQL account surface, on the shipping schema registration: the Avatar type is the declared fields only, the
/// second sign-in step can be completed over GraphQL, a request carries one public account operation, the request limits
/// are explicit, and sign-in records the connection address.
/// </summary>
public class GraphQlAccountSurfaceTests
{
    private static async Task<(IRequestExecutor Executor, ServiceProvider Provider)> ExecutorAsync(DefaultHttpContext context)
    {
        var services = new ServiceCollection();
        // One HTTP request for the whole test (the shipping accessor keeps it in an async local set by the host).
        services.AddSingleton<IHttpContextAccessor>(new OneRequest(context));
        // MFA switched off on this node (no settings): authenticateMfa answers without touching any store.
        services.AddSingleton(new MfaService(() => null, null, null));
        services.AddGraphQLServer()
            .DisableIntrospection(false)
            .AddWeb4RequestLimits()
            .AddType(new AnyType("JSON"))
            .BindRuntimeType<Dictionary<string, object>>("JSON")
            .AddQueryType<Query>()
            .AddMutationType<Mutation>()
            .UseField<OASISGraphQLAuthorizationMiddleware>()
            .AddType<GraphQL.Types.AvatarType>()
            .AddType<GraphQL.Types.HolonType>()
            .AddOasisDataTypes()
            .TryAddTypeInterceptor<OASISMethodFieldTypeInterceptor>();
        var provider = services.BuildServiceProvider();
        context.RequestServices = provider;
        var executor = await provider.GetRequiredService<IRequestExecutorProvider>().GetExecutorAsync();
        return (executor, provider);
    }

    private static string AvatarTypeSdl(object schema)
    {
        var sdl = schema.ToString()!;
        var start = sdl.IndexOf("type Avatar ", StringComparison.Ordinal);
        Assert.True(start >= 0, "The schema has no Avatar type.");
        return sdl.Substring(start, sdl.IndexOf('}', start) - start);
    }

    [Fact]
    public async Task AvatarType_HasOnlyItsDeclaredFields()
    {
        var (executor, provider) = await ExecutorAsync(new DefaultHttpContext());
        await using var _ = provider;
        var avatar = AvatarTypeSdl(executor.Schema);

        foreach (var declared in new[] { "id:", "username:", "email:", "avatarType:", "jwtToken:", "refreshToken:", "verificationToken:", "providerWallets:", "mfaRequired:", "mfaChallengeToken:" })
            Assert.Contains(declared, avatar);
        foreach (var undeclared in new[] { "metaData:", "resetTokenExpires:", "passwordReset:", "voiceprintId:", "herzVoiceprintId:", "providerUniqueStorageKey:", "providerMetaData:", "original:", "createdByAvatar:", "versionSeal:", "password:", "resetToken:", "refreshTokens:" })
            Assert.DoesNotContain(undeclared, avatar);
    }

    [Fact]
    public async Task SecondSignInStep_IsAPublicMutation()
    {
        var (executor, provider) = await ExecutorAsync(new DefaultHttpContext());
        await using var _ = provider;

        var result = (await executor.ExecuteAsync("mutation { authenticateMfa(challengeToken: \"challenge\", code: \"123456\") { id } }")).ToJson();

        // Anonymous callers reach the resolver (the step exists to finish a sign-in); this node has MFA off.
        Assert.True(result.Contains("MFA_NOT_ENABLED"), result);
        Assert.False(result.Contains("AUTH_NOT_AUTHENTICATED"), result);
    }

    [Fact]
    public async Task ARequestCarriesOneAccountOperation_AliasesIncluded()
    {
        var (executor, provider) = await ExecutorAsync(new DefaultHttpContext());
        await using var _ = provider;

        var result = (await executor.ExecuteAsync(
            "mutation { a: authenticateMfa(challengeToken: \"x\", code: \"1\") { id } b: authenticateMfa(challengeToken: \"y\", code: \"2\") { id } c: forgotPassword(email: \"someone@example.org\") }")).ToJson();

        Assert.True(Count(result, "MFA_NOT_ENABLED") == 1, result);
        Assert.True(Count(result, "ACCOUNT_OPERATION_LIMIT") == 2, result);
    }

    [Fact]
    public void AccountOperationAdmission_IsPerHttpRequest()
    {
        var first = new DefaultHttpContext();
        Assert.True(GraphQLAccountOperationAdmission.TryAdmit(first));
        Assert.False(GraphQLAccountOperationAdmission.TryAdmit(first));
        Assert.True(GraphQLAccountOperationAdmission.TryAdmit(new DefaultHttpContext()));
        Assert.False(GraphQLAccountOperationAdmission.TryAdmit(null!));
    }

    private sealed class OneRequest(HttpContext context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }

    [Fact]
    public async Task SelectionsDeeperThanTheLimit_AreRefused_ToolingIntrospectionWorks()
    {
        // A chain of distinct types (Level0.next is a Level1, and so on), so only the depth limit applies, not the
        // repeated-coordinate rule.
        const int levels = GraphQLRequestLimits.MaxExecutionDepth + 4;
        var services = new ServiceCollection();
        // Introspection on, as the shipping schema has it (Startup).
        var builder = services.AddGraphQLServer().DisableIntrospection(false).AddWeb4RequestLimits()
            .AddQueryType(d => d.Name("Query").Field("node").Type(new HotChocolate.Language.NamedTypeNode("Level0")).Resolve(new object()));
        for (int i = 0; i < levels; i++)
        {
            int level = i;
            builder.AddObjectType(d =>
            {
                d.Name($"Level{level}");
                d.Field("name").Type<StringType>().Resolve("level");
                if (level + 1 < levels)
                    d.Field("next").Type(new HotChocolate.Language.NamedTypeNode($"Level{level + 1}")).Resolve(new object());
            });
        }
        await using var provider = services.BuildServiceProvider();
        var executor = await provider.GetRequiredService<IRequestExecutorProvider>().GetExecutorAsync();
        // A selection depth of n: node, n - 2 nested "next" fields and name.
        string Nested(int depth) { var q = "name"; for (int i = 2; i < depth; i++) q = $"next {{ {q} }}"; return $"{{ node {{ {q} }} }}"; }

        var allowed = (await executor.ExecuteAsync(Nested(GraphQLRequestLimits.MaxExecutionDepth - 1))).ToJson();
        Assert.False(allowed.Contains("\"errors\""), allowed);
        var refused = (await executor.ExecuteAsync(Nested(GraphQLRequestLimits.MaxExecutionDepth + 2))).ToJson();
        Assert.True(refused.Contains("execution depth"), refused);

        // Tooling introspection (GraphiQL nests ofType nine deep) still works.
        var ofType = "name";
        for (int i = 0; i < 9; i++) ofType = $"ofType {{ {ofType} }}";
        var introspection = (await executor.ExecuteAsync($"{{ __schema {{ types {{ fields {{ type {{ {ofType} }} }} }} }} }}")).ToJson();
        Assert.False(introspection.Contains("\"errors\""), introspection.Length > 2000 ? introspection.Substring(0, 2000) : introspection);
    }

    [Fact]
    public async Task TooManyFields_AreRefusedByTheParser()
    {
        var (executor, provider) = await ExecutorAsync(new DefaultHttpContext());
        await using var _ = provider;
        var aliases = string.Join(" ", Enumerable.Range(0, GraphQLRequestLimits.MaxFields + 1).Select(i => $"a{i}: __typename"));

        var result = (await executor.ExecuteAsync($"{{ {aliases} }}")).ToJson();

        Assert.Contains("\"errors\"", result);
        Assert.DoesNotContain("\"a0\"", result);
    }

    [Fact]
    public void ClientAddress_IsTheConnectionAddress_NotAForwardedHeader()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7").MapToIPv6();
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.1, 10.0.0.2";
        Assert.Equal("203.0.113.7", ClientAddress.Of(context));

        context.Connection.RemoteIpAddress = IPAddress.Parse("2001:db8::5");
        Assert.Equal("2001:db8::5", ClientAddress.Of(context));

        Assert.Equal(string.Empty, ClientAddress.Of(new DefaultHttpContext()));
        Assert.Equal(string.Empty, ClientAddress.Of(null!));
    }

    private static DefaultHttpContext SignedIn(AvatarType? caller)
    {
        var context = new DefaultHttpContext();
        if (caller != null)
            context.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(caller.Value) };
        return context;
    }

    [Theory]
    [InlineData(null, "AUTH_NOT_AUTHENTICATED")]
    [InlineData(AvatarType.User, "AVATAR_NOT_CALLER")]
    public async Task UpdateAvatar_RefusesAnAnonymousCallerAndAnotherAvatar(AvatarType? caller, string code)
    {
        var (executor, provider) = await ExecutorAsync(SignedIn(caller));
        await using var _ = provider;

        var result = (await executor.ExecuteAsync($"mutation {{ updateAvatar(id: \"{Guid.NewGuid()}\", firstName: \"x\") {{ id }} }}")).ToJson();

        Assert.True(result.Contains(code), result);
    }

    [Theory]
    [InlineData("email")]
    [InlineData("username")]
    public async Task UpdateAvatar_TakesNoEmailOrUsername(string argument)
    {
        var (executor, provider) = await ExecutorAsync(SignedIn(AvatarType.Wizard));
        await using var _ = provider;

        var result = (await executor.ExecuteAsync($"mutation {{ updateAvatar(id: \"{Guid.NewGuid()}\", {argument}: \"x@example.test\") {{ id }} }}")).ToJson();

        Assert.True(result.Contains("\"errors\"") && result.Contains(argument), result);
    }

    private static int Count(string text, string value)
    {
        int count = 0, index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0) { count++; index += value.Length; }
        return count;
    }
}
