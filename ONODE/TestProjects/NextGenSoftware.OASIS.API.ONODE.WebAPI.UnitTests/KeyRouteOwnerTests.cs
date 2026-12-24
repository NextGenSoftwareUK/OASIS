using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar; // not the gRPC message of the same name

    /// <summary>Private keys go to their owner only, Wizards included. Each route refuses before anything is read.</summary>
    public class KeyRouteOwnerTests
    {
        // Built without their constructors, which open storage: a refused call must not reach it.
        private static T As<T>(AvatarType type) where T : OASISControllerBase
        {
            var controller = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
            controller.Avatar = new Avatar { Id = Guid.NewGuid(), Username = "caller", AvatarType = new EnumValue<AvatarType>(type) };
            return controller;
        }

        private static void Refused<T>(OASISResult<T> result)
        {
            Assert.True(result.IsError);
            Assert.StartsWith("Unauthorized.", result.Message);
            Assert.Null((object?)result.Result);
        }

        [Theory]
        [InlineData(AvatarType.User)]
        [InlineData(AvatarType.Wizard)]
        public void AnotherAvatarsPrivateKeysAreRefused(AvatarType type)
        {
            Refused(As<KeysController>(type).GetAllProviderPrivateKeysForAvatarById(Guid.NewGuid()));
            Refused(As<KeysController>(type).GetAllProviderPrivateKeysForAvatarByUsername("someone-else"));
            Refused(As<EOSIOController>(type).GetTelosAccountPrivateKeyForAvatar(Guid.NewGuid()));
            Refused(As<HolochainController>(type).GetHolochainAgentPrivateKeysForAvatar(Guid.NewGuid()));
            Refused(As<KeysController>(type).GetProviderPrivateKeyForAvatarById(
                new ProviderKeyForAvatarParams { AvatarID = Guid.NewGuid().ToString(), ProviderType = "SolanaOASIS" }));
            Refused(As<KeysController>(type).GetProviderPrivateKeyForAvatarByUsername(
                new ProviderKeyForAvatarParams { AvatarUsername = "someone-else", ProviderType = "SolanaOASIS" }));
            Refused(As<AvatarKeyController>(type).GetProviderPrivateKeysById(Guid.NewGuid()).Result);
            Refused(As<AvatarKeyController>(type).GetProviderPrivateKeysByUsername("someone-else").Result);
        }

        [Theory]
        [InlineData(typeof(EOSIOController), "GetAvatarForEOSIOAccountName")]
        [InlineData(typeof(HolochainController), "GetAvatarForHolochainAgentId")]
        public void LoadingAWholeAvatarByAChainIdIsForWizards(Type controller, string action)
        {
            var authorize = controller.GetMethod(action)!.GetCustomAttributesData()
                .Single(a => a.AttributeType.Name == "AuthorizeAttribute");
            var allowed = authorize.ConstructorArguments.SelectMany(a =>
                a.Value is IEnumerable<CustomAttributeTypedArgument> many ? many.Select(v => v.Value) : new[] { a.Value });
            Assert.Equal(new object[] { (int)AvatarType.Wizard }, allowed.Select(v => (object)Convert.ToInt32(v)).ToArray());
        }
    }
}
