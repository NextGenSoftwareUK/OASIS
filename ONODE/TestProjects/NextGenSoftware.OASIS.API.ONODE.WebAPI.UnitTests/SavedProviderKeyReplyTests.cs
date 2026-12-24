using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using HotChocolate;
using HotChocolate.Execution;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar; // not the gRPC message of the same name

    /// <summary>No reply carries an AI provider key an avatar saved, whichever API writes it.</summary>
    public class SavedProviderKeyReplyTests
    {
        private const string Saved = "web6_apikey_openai";

        private static Dictionary<string, object> MetaData() => new() { [Saved] = "stored-value", ["colour"] = "blue" };

        [Fact]
        public void RestLeavesSavedKeysOutOfAvatarsAndHolonsWithoutChangingThem()
        {
            var options = new JsonSerializerOptions();
            Startup.ConfigureApiJson(options);
            var avatar = new Avatar { MetaData = MetaData() };
            IHolon holon = new Holon { MetaData = MetaData() };

            foreach (var json in new[]
            {
                JsonSerializer.Serialize<IAvatar>(avatar, options), JsonSerializer.Serialize(avatar, options),
                JsonSerializer.Serialize(holon, options), JsonSerializer.Serialize(new { result = new[] { holon } }, options)
            })
                json.Should().NotContain(SavedProviderKeys.Prefix).And.NotContain("stored-value").And.Contain("blue");

            avatar.MetaData.Should().ContainKey(Saved, "writing a reply must not change what would be saved");
            holon.MetaData.Should().ContainKey(Saved);
        }

        [Fact]
        public void GrpcRepliesLoseSavedKeysFromJsonText()
        {
            var reply = new JsonResponse { Json = JsonSerializer.Serialize(new Avatar { MetaData = MetaData() }) };

            SavedProviderKeyReplies.Remove(reply);

            reply.Json.Should().NotContain(SavedProviderKeys.Prefix).And.Contain("blue");
        }

        public class Fields
        {
            public Dictionary<string, string> GetMetaData() => new() { [Saved] = "stored-value", ["colour"] = "blue" };
        }

        [Fact]
        public async Task GraphQLLeavesSavedKeysOutOfDictionaries()
        {
            var executor = await new ServiceCollection().AddGraphQL().AddQueryType<Fields>()
                .UseField<SavedProviderKeyFieldMiddleware>().BuildRequestExecutorAsync();

            var json = (await executor.ExecuteAsync("{ metaData { key value } }")).ToJson();

            json.Should().NotContain(SavedProviderKeys.Prefix).And.NotContain("stored-value").And.Contain("blue");
        }
    }
}
