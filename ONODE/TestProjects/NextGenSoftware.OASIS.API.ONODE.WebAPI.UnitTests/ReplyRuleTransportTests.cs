using System.Text.Json;
using FluentAssertions;
using HotChocolate;
using HotChocolate.Execution;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar; // not the gRPC message of the same name

    /// <summary>Operations that answer with JSON text are held to the same rule as typed replies, at the transport.</summary>
    public class ReplyRuleTransportTests
    {
        private static readonly Guid Owner = Guid.NewGuid();

        private static string AvatarText() => JsonSerializer.Serialize(new
        {
            Username = "owner",
            Password = "stored-password",
            ProviderWallets = new[] { new { AvatarId = Owner, PublicKey = "public", PrivateKey = "stored-key", SecretRecoveryPhrase = "stored-words" } }
        });

        private static void SignInAsWizard()
        {
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = new Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard) };
            new HttpContextAccessor().HttpContext = context;
        }

        [Fact]
        public void AGrpcReplyHeldAsTextGivesAWizardNoneOfAnothersSecrets()
        {
            SignInAsWizard();
            var json = new ONODE.WebAPI.Grpc.JsonResponse { Json = AvatarText() };
            var value = new ONODE.WebAPI.Grpc.StringResponse { Value = AvatarText() };

            SavedProviderKeyReplies.Remove(json);
            SavedProviderKeyReplies.Remove(value);

            json.Json.Should().Contain("public").And.NotContain("stored-");
            value.Value.Should().Contain("public").And.NotContain("stored-");
        }

        public class Fields
        {
            public string GetAvatar() => AvatarText();
        }

        [Fact]
        public async Task AGraphQLTextFieldGivesAWizardNoneOfAnothersSecrets()
        {
            SignInAsWizard();
            var executor = await new ServiceCollection().AddGraphQL().AddQueryType<Fields>()
                .UseField<SavedProviderKeyFieldMiddleware>().BuildRequestExecutorAsync();

            var reply = ((OperationResult)await executor.ExecuteAsync("{ avatar }")).ToJson();

            reply.Should().Contain("public").And.NotContain("stored-");
        }
    }
}
