using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using Adapter = NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop.HoloOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop.IntegrationTests
{
    [TestClass]
    public class ConductorRoundTripTests
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        /// <summary>Needs a running Holochain conductor with the OASIS hApp installed.</summary>
        [TestMethod]
        public async Task Holon_SavedToTheConductor_LoadsBack()
        {
            var provider = new Adapter(Required("OASIS_HOLOCHAIN_ADMIN_URI"));
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            try
            {
                var holon = new Holon { Id = Guid.NewGuid(), Name = "holo-it-" + Guid.NewGuid().ToString("N") };
                var saved = await provider.SaveHolonAsync(holon);
                Assert.IsFalse(saved.IsError, saved.Message);
                var loaded = await provider.LoadHolonAsync(holon.Id);
                Assert.IsFalse(loaded.IsError, loaded.Message);
                Assert.AreEqual(holon.Name, loaded.Result.Name);
            }
            finally { await provider.DeActivateProviderAsync(); }
        }
    }
}
