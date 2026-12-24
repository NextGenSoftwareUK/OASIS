using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using HotChocolate;
using HotChocolate.Execution;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>The real Mutation type, behind the host's root-field authorization, refuses account changes from anyone who is not a signed-in Wizard.</summary>
    public class GraphQlMutationAuthorizationTests
    {
        private static readonly string[] AnonymousMutations = { "register", "authenticate", "verifyEmail", "forgotPassword", "resetPassword" };

        public class MinimalQuery { public string Ping { get; set; } = "pong"; }

        private static async Task<OperationResult> RunAsync(string mutation, AvatarType? caller)
        {
            var http = new DefaultHttpContext();
            if (caller != null)
                http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(caller.Value) };
            var executor = await new ServiceCollection()
                .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = http })
                .AddGraphQL()
                .AddType(new HotChocolate.Types.AnyType("JSON"))
                .BindRuntimeType<System.Collections.Generic.Dictionary<string, object>>("JSON")
                .AddQueryType<MinimalQuery>()
                .AddMutationType<Mutation>()
                .UseField<OASISGraphQLAuthorizationMiddleware>()
                .AddType<NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL.Types.AvatarType>()
                .AddType<NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL.Types.HolonType>()
                .AddOasisDataTypes()
                .TryAddTypeInterceptor<OASISMethodFieldTypeInterceptor>()
                .BuildRequestExecutorAsync();
            return (OperationResult)await executor.ExecuteAsync(mutation);
        }

        [Theory]
        [InlineData(null, "AUTH_NOT_AUTHENTICATED")]
        [InlineData(AvatarType.User, "AVATAR_NOT_CALLER")]
        public async Task UpdateAvatar_refuses_an_anonymous_caller_and_a_caller_who_is_not_that_avatar(AvatarType? caller, string code)
        {
            var result = await RunAsync($"mutation {{ updateAvatar(id: \"{Guid.NewGuid()}\", firstName: \"x\") {{ id }} }}", caller);

            result.Errors.Should().Contain(e => e.Code == code, result.ToJson());
        }

        [Theory]
        [InlineData("email")]
        [InlineData("username")]
        public async Task UpdateAvatar_no_longer_takes_an_email_or_username(string argument)
        {
            var result = await RunAsync($"mutation {{ updateAvatar(id: \"{Guid.NewGuid()}\", {argument}: \"x@example.test\") {{ id }} }}", AvatarType.Wizard);

            result.Errors.Should().NotBeNullOrEmpty();
            result.Errors![0].Message.Should().Contain(argument);
        }

        [Theory]
        [InlineData("deleteAvatar(id: \"00000000-0000-0000-0000-000000000001\")")]
        [InlineData("deleteAvatarByEmail(email: \"victim@example.test\")")]
        [InlineData("logoutAllSessions(avatarId: \"00000000-0000-0000-0000-000000000001\")")]
        public async Task Other_avatar_mutations_are_refused_to_anonymous_callers(string field)
        {
            var result = await RunAsync($"mutation {{ {field} }}", caller: null);

            result.Errors.Should().ContainSingle(e => e.Code == "AUTH_NOT_AUTHENTICATED", result.ToJson());
        }

        [Fact]
        public void Only_the_sign_in_flow_is_open_to_anonymous_callers_and_no_other_mutation_is_on_a_public_or_avatar_list()
        {
            ApiSurfaceAuthorization.PublicGraphQLRootFields.Should().BeEquivalentTo(AnonymousMutations);

            var mutations = typeof(Mutation).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(m => char.ToLowerInvariant(m.Name[0]) + m.Name.Substring(1)).ToList();
            mutations.Should().Contain("updateAvatar");
            foreach (var name in mutations.Except(AnonymousMutations).Except(new[] { "observePlace" }))
                ApiSurfaceAuthorization.PublicGraphQLRootFields.Should().NotContain(name);
        }
    }
}
