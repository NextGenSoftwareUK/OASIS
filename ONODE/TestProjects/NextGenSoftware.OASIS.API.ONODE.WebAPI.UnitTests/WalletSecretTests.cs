using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using HotChocolate;
using HotChocolate.Execution;
using HotChocolate.Types;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar; // not the gRPC message of the same name

    /// <summary>A wallet's private key and recovery phrase go to its owner and to nobody else, Wizards included.</summary>
    public class WalletSecretTests
    {
        private static readonly Guid Owner = Guid.NewGuid();

        private static ProviderWallet Wallet() => new()
        {
            AvatarId = Owner, WalletAddress = "address", PublicKey = "public", PrivateKey = "stored-key", SecretRecoveryPhrase = "stored-words"
        };

        private static Avatar Caller(Guid id, AvatarType type) => new() { Id = id, AvatarType = new EnumValue<AvatarType>(type) };

        private static HttpContext SignIn(IAvatar caller)
        {
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = caller;
            new HttpContextAccessor().HttpContext = context;
            return context;
        }

        private static string Rest<T>(T reply)
        {
            var options = new JsonSerializerOptions();
            Startup.ConfigureApiJson(options);
            return JsonSerializer.Serialize(reply, options);
        }

        private static IEnumerable<string> Replies()
        {
            yield return Rest(new OASISResult<IProviderWallet> { Result = Wallet() });
            yield return Rest(new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>
            {
                Result = new() { [ProviderType.SolanaOASIS] = new() { Wallet() } }
            });
            var avatar = Caller(Owner, AvatarType.User);
            avatar.ProviderWallets = new() { [ProviderType.SolanaOASIS] = new() { Wallet() } };
            yield return Rest<IAvatar>(avatar);
        }

        [Theory]
        [InlineData(AvatarType.User)]
        [InlineData(AvatarType.Wizard)]
        public void NobodyElseGetsAKeyOrAPhrase(AvatarType type)
        {
            SignIn(Caller(Guid.NewGuid(), type));

            foreach (var reply in Replies())
                reply.Should().NotContain("stored-key").And.NotContain("stored-words").And.Contain("address");
        }

        [Fact]
        public void TheOwnerGetsTheirWalletAsBefore()
        {
            SignIn(Caller(Owner, AvatarType.User));

            foreach (var reply in Replies())
                reply.Should().Contain("stored-key").And.Contain("stored-words");
        }

        [Theory]
        [InlineData(AvatarType.User, true)]
        [InlineData(AvatarType.Wizard, false)]
        public async Task OnlyAWizardLooksUpAnotherAvatarsDefaultWallet(AvatarType type, bool refused)
        {
            var controller = new WalletController { ControllerContext = new ControllerContext { HttpContext = SignIn(Caller(Guid.NewGuid(), type)) } };
            OASISResult<IProviderWallet> result = null;

            await Record.ExceptionAsync(async () => result = await controller.GetAvatarDefaultWalletByIdAsync(Owner, ProviderType.SolanaOASIS));

            (result?.ErrorCode == "AVATAR_OPERATION_FORBIDDEN").Should().Be(refused);
        }

        public class Fields
        {
            public ProviderWallet GetWallet() => Wallet();
        }

        [Fact]
        public async Task GraphQLGivesAnothersWalletWithoutItsKeys()
        {
            SignIn(Caller(Guid.NewGuid(), AvatarType.Wizard));
            // Only the fields asked for: HotChocolate cannot infer a whole ProviderWallet.
            var executor = await new ServiceCollection().AddGraphQL().AddQueryType<Fields>()
                .AddType(new ObjectType<ProviderWallet>(wallet =>
                {
                    wallet.BindFieldsExplicitly();
                    wallet.Field(w => w.WalletAddress);
                    wallet.Field(w => w.PrivateKey);
                    wallet.Field(w => w.SecretRecoveryPhrase);
                }))
                .UseField<SavedProviderKeyFieldMiddleware>().BuildRequestExecutorAsync();

            var json = (await executor.ExecuteAsync("{ wallet { walletAddress privateKey secretRecoveryPhrase } }")).ToJson();

            json.Should().Contain("address").And.NotContain("stored-key").And.NotContain("stored-words");
        }

        /// <summary>Every type a REST operation can answer with that has a key or phrase field is a stored wallet, which the
        /// reply rule covers, or a key pair just generated for the caller.</summary>
        [Fact]
        public void NoOtherReplyTypeCarriesAKeyOrPhrase()
        {
            var seen = new HashSet<Type>();
            var from = new Dictionary<Type, string>();
            var queue = new Queue<Type>(typeof(Startup).Assembly.GetTypes()
                .Where(type => typeof(ControllerBase).IsAssignableFrom(type))
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(method => !method.IsSpecialName) // property accessors are not routes
                .Select(method => { from.TryAdd(method.ReturnType, method.DeclaringType!.Name + "." + method.Name); return method.ReturnType; }));
            var others = new SortedSet<string>();

            while (queue.Count > 0)
            {
                var type = queue.Dequeue();
                if (!seen.Add(type)) continue;
                var via = from.GetValueOrDefault(type, type.Name);
                if (type.HasElementType) { from.TryAdd(type.GetElementType(), via); queue.Enqueue(type.GetElementType()); }
                foreach (var argument in type.GetGenericArguments()) { from.TryAdd(argument, via); queue.Enqueue(argument); }
                if (type.Namespace?.StartsWith("NextGenSoftware", StringComparison.Ordinal) != true) continue;

                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    from.TryAdd(property.PropertyType, via + " > " + type.Name + "." + property.Name);
                    queue.Enqueue(property.PropertyType);
                    if (WalletSecrets.IsSecret(property.Name) && !typeof(IProviderWallet).IsAssignableFrom(type) &&
                        !type.Name.Contains("KeyPair", StringComparison.Ordinal))
                        others.Add(type.FullName + " by " + via);
                }
            }

            seen.Should().Contain(typeof(IProviderWallet), "the walk must reach the wallet replies");
            others.Should().BeEmpty();
        }
    }
}
