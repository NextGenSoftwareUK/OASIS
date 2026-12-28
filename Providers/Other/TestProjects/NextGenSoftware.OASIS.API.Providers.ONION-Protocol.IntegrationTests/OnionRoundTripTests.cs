using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.ONION_Protocol;

namespace NextGenSoftware.OASIS.API.Providers.ONION_Protocol.IntegrationTests
{
    [TestClass]
    public class OnionRoundTripTests
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        /// <summary>Needs a Tor SOCKS proxy and an onion-hosted OASIS storage service.</summary>
        [TestMethod]
        public async Task Holon_SavedThroughTor_LoadsBackAndDeletes()
        {
            var provider = new OnionOASIS(Required("ONION_SERVICE_URL"), Required("ONION_SERVICE_TOKEN"), RandomNumberGenerator.GetBytes(32),
                Environment.GetEnvironmentVariable("ONION_SOCKS_HOST") ?? "127.0.0.1",
                int.Parse(Environment.GetEnvironmentVariable("ONION_SOCKS_PORT") ?? "9050"));
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            try
            {
                var holon = new Holon { Id = Guid.NewGuid(), Name = "onion-it-" + Guid.NewGuid().ToString("N") };
                var saved = await provider.SaveHolonAsync(holon);
                Assert.IsFalse(saved.IsError, saved.Message);
                var loaded = await provider.LoadHolonAsync(holon.Id);
                Assert.IsFalse(loaded.IsError, loaded.Message);
                Assert.AreEqual(holon.Name, loaded.Result.Name);
                var deleted = await provider.DeleteHolonAsync(holon.Id);
                Assert.IsFalse(deleted.IsError, deleted.Message);
            }
            finally { await provider.DeActivateProviderAsync(); }
        }
    }
}
