using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.IntelOpenVINOOASIS.IntegrationTests
{
    /// <summary>Real network behaviour: no OVMS is listening, so activation must report the failure (never success).</summary>
    [TestClass]
    public class IntelOpenVINOOASISIntegrationTests
    {
        [TestMethod, TestCategory("Integration")]
        public async Task Activation_against_a_closed_port_reports_an_error()
        {
            var provider = new IntelOpenVINOOASIS("http://127.0.0.1:1");
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError, "Activation must fail when OVMS is unreachable.");
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
