using System.Text.RegularExpressions;
using HotChocolate;
using HotChocolate.Execution;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The GraphQL password reset mutations match the REST routes: forgotPassword takes an optional returnUrl, and
/// resetPassword needs only the token and the new password, because the emailed token is the proof of ownership.
/// </summary>
public class GraphQlPasswordResetSchemaTests
{
    // The mutation field's argument list as the shipping schema prints it, for example "token: String!, newPassword: String!".
    private static async Task<string> ArgumentsOfAsync(string field)
    {
        var services = new ServiceCollection();
        services.AddGraphQLServer()
            .DisableIntrospection(false)
            .AddType(new HotChocolate.Types.AnyType("JSON"))
            .BindRuntimeType<Dictionary<string, object>>("JSON")
            .AddQueryType<Query>()
            .AddMutationType<Mutation>()
            .AddType<GraphQL.Types.AvatarType>()
            .AddType<GraphQL.Types.HolonType>()
            .AddOasisDataTypes()
            .TryAddTypeInterceptor<OASISMethodFieldTypeInterceptor>();

        await using var provider = services.BuildServiceProvider();
        var executor = await provider.GetRequiredService<IRequestExecutorProvider>().GetExecutorAsync();
        var match = Regex.Match(executor.Schema.ToString(), @"\n\s*" + field + @"\((?<args>[^)]*)\)");
        Assert.True(match.Success, field + " is missing from the schema");
        return Regex.Replace(match.Groups["args"].Value, @"\s+", " ").Trim();
    }

    [Fact]
    public async Task ResetPasswordNeedsOnlyTheTokenAndTheNewPassword()
    {
        var arguments = await ArgumentsOfAsync("resetPassword");

        // oldPassword comes last and is nullable, so a client can leave it out.
        Assert.Matches(@"^token: String!?, newPassword: String!?, oldPassword: String( = null)?$", arguments);
    }

    [Fact]
    public async Task ForgotPasswordTakesAnOptionalReturnUrl()
    {
        var arguments = await ArgumentsOfAsync("forgotPassword");

        Assert.Matches(@"^email: String!?, returnUrl: String( = null)?$", arguments);
    }
}
