using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public sealed class ProviderListChoiceTests
    {
        private static async Task<bool> Runs(Dictionary<string, object> arguments, AvatarType? caller)
        {
            var http = new DefaultHttpContext();
            if (caller.HasValue)
                http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar
                    { AvatarType = new EnumValue<AvatarType>(caller.Value) };
            var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
            var executing = new ActionExecutingContext(action, new List<IFilterMetadata>(), arguments, new object());
            var ran = false;
            await new NodeRoutingAuthorizationFilter().OnActionExecutionAsync(executing, () =>
            {
                ran = true;
                return Task.FromResult(new ActionExecutedContext(action, new List<IFilterMetadata>(), new object()));
            });
            return ran;
        }

        private static Dictionary<string, object> Body(OASISRequest request) => new() { ["request"] = request };

        public static IEnumerable<object[]> Choices()
        {
            yield return new object[] { Body(new OASISRequest { AutoReplicationProviders = "SolanaOASIS" }) };
            yield return new object[] { Body(new OASISRequest { AutoFailOverProviders = "EthereumOASIS" }) };
            yield return new object[] { Body(new OASISRequest { AutoLoadBalanceProviders = "ArbitrumOASIS" }) };
            yield return new object[] { Body(new OASISRequest { AutoReplicationMode = "on" }) };
            yield return new object[] { new Dictionary<string, object> { ["autoReplicationProviders"] = "SolanaOASIS" } };
            yield return new object[] { new Dictionary<string, object> { ["autoReplicationMode"] = "ON" } };
        }

        [Theory]
        [MemberData(nameof(Choices))]
        public async Task OnlyAWizardChoosesProviders(Dictionary<string, object> arguments)
        {
            Assert.False(await Runs(arguments, null));
            Assert.False(await Runs(arguments, AvatarType.User));
            Assert.True(await Runs(arguments, AvatarType.Wizard));
        }

        [Fact]
        public async Task AUserCanLeaveTheChoiceToTheNode()
        {
            Assert.True(await Runs(Body(new OASISRequest()), AvatarType.User));
            Assert.True(await Runs(Body(new OASISRequest
            {
                AutoReplicationProviders = "DEFAULT", AutoFailOverProviders = "default", AutoLoadBalanceProviders = "",
                AutoReplicationMode = "OFF", AutoFailOverMode = "ON"
            }), null));
        }
    }
}
