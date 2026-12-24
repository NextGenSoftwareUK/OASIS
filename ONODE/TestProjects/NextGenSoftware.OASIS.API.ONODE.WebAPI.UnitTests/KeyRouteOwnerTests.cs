using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using Grpc.Core;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar; // not the gRPC message of the same name

    /// <summary>Private keys go to their owner only, Wizards included. Each operation refuses before anything is read.</summary>
    public class KeyRouteOwnerTests
    {
        private static readonly Regex ReadsKeys = new(@"^Get\w*(PrivateKey|RecoveryPhrase|SeedPhrase|Mnemonic)", RegexOptions.IgnoreCase);

        /// <summary>Every controller, GraphQL and gRPC operation that reads a private key or phrase, found by name.</summary>
        private static IEnumerable<MethodInfo> KeyReads() => typeof(Startup).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract &&
                (typeof(ControllerBase).IsAssignableFrom(type) ||
                 type.Namespace?.EndsWith(".GraphQL", StringComparison.Ordinal) == true ||
                 type.Namespace?.EndsWith(".GrpcServices", StringComparison.Ordinal) == true))
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => !method.IsSpecialName && ReadsKeys.IsMatch(method.Name));

        // Someone else, in whatever shape the parameter takes.
        private static object Argument(Type type, string name)
        {
            if (type == typeof(Guid)) return Guid.NewGuid();
            if (type == typeof(string)) return name.Contains("Id", StringComparison.OrdinalIgnoreCase) ? Guid.NewGuid().ToString()
                : name.Equals("ProviderType", StringComparison.OrdinalIgnoreCase) ? "SolanaOASIS" : "someone-else";
            if (type.IsValueType) return Activator.CreateInstance(type);
            if (type == typeof(ServerCallContext)) return null;

            var request = Activator.CreateInstance(type);
            foreach (var property in type.GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
                property.SetValue(request, Argument(typeof(string), property.Name));
            return request;
        }

        private static async Task<object> Invoke(MethodInfo method, AvatarType type)
        {
            var caller = new Avatar { Id = Guid.NewGuid(), Username = "caller", AvatarType = new EnumValue<AvatarType>(type) };
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = caller;
            new HttpContextAccessor().HttpContext = context;

            var target = RuntimeHelpers.GetUninitializedObject(method.DeclaringType!);
            if (target is OASISControllerBase controller)
            {
                controller.ControllerContext = new ControllerContext { HttpContext = context };
                controller.Avatar = caller;
            }

            object result = method.Invoke(target, method.GetParameters().Select(p => Argument(p.ParameterType, p.Name)).ToArray());
            if (result is not Task task) return result;
            await task;
            return task.GetType().GetProperty("Result")!.GetValue(task);
        }

        private static void Refused(object result, string operation)
        {
            if (result is string text) { Assert.True(string.IsNullOrEmpty(text), operation); return; }
            if (result is IEnumerable<string> texts) { Assert.False(texts.Any(), operation); return; }

            Assert.True(result != null, operation);
            var type = result.GetType();
            // OASISHttpResponseMessage carries the OASISResult; the others are one.
            if (type.GetProperty("IsError") == null) { result = type.GetProperty("Result")!.GetValue(result); type = result.GetType(); }

            Assert.True((bool)type.GetProperty("IsError")!.GetValue(result), operation);
            var carried = (type.GetProperty("Result") ?? type.GetProperty("Value") ?? type.GetProperty("Values"))?.GetValue(result);
            Assert.True(carried == null || carried is string { Length: 0 } || carried is IEnumerable and not string && !((IEnumerable)carried).Cast<object>().Any(), operation);
        }

        [Theory]
        [InlineData(AvatarType.User)]
        [InlineData(AvatarType.Wizard)]
        public async Task AnotherAvatarsPrivateKeysAreRefusedByEveryOperationThatReadsThem(AvatarType type)
        {
            var reads = KeyReads().ToList();
            Assert.True(reads.Count >= 11, "found only " + reads.Count);

            var open = new List<string>();
            foreach (var method in reads)
            {
                string operation = method.DeclaringType!.Name + "." + method.Name;
                // An operation that got past its check fails on the storage this object does not have.
                try { Refused(await Invoke(method, type), operation); }
                catch (Exception error) { open.Add(operation + ": " + (error.InnerException ?? error).Message.Split('\n')[0]); }
            }

            Assert.Empty(open);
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
