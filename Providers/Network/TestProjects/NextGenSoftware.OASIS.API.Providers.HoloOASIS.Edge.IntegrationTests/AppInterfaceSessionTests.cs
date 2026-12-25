using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge;
using NextGenSoftware.OASIS.Edge.Runtime.Holochain;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge.IntegrationTests
{
    [TestClass]
    public class AppInterfaceSessionTests
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        /// <summary>Needs a conductor app interface port and an authentication token issued for the installed app.</summary>
        [TestMethod]
        public async Task SessionFactory_ConnectsToTheAppInterfaceAndReportsAFailedZomeCall()
        {
            var session = new HolochainAndroidAppSession
            {
                Port = int.Parse(Required("OASIS_HOLO_APP_PORT")),
                AuthenticationToken = Convert.FromBase64String(Required("OASIS_HOLO_APP_TOKEN"))
            };
            var connected = await new HoloNetEdgeSessionFactory().ConnectAsync(
                Environment.GetEnvironmentVariable("OASIS_HOLO_APP_ID") ?? "oasis", session, CancellationToken.None);
            Assert.IsFalse(connected.IsError, connected.Message);
            await using var client = connected.Result;
            var call = await client.CallAsync("no_such_zome", "no_such_function",
                new System.Collections.Generic.Dictionary<string, object>(), CancellationToken.None);
            Assert.IsTrue(call.IsError, "A zome that does not exist must be reported as a failure.");
        }
    }
}
