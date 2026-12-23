using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.UnitTests
{
    /// <summary>
    /// The read-only sandbox source points at a fixed compose host that does not exist here, so activation must report an error.
    /// Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class OwnedSandboxQuerySourceTests
    {
        [TestMethod]
        public async Task Activation_WithoutTheSandboxHost_IsAnErrorNotASuccess()
        {
            using var source = D1WorkerSymbolQuerySource.ForOwnedSandbox(Guid.NewGuid());
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var result = await source.ActivateQuerySourceAsync(timeout.Token);
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
        }

        [TestMethod]
        public void Configuration_ThatIsNotExact_IsRefused()
        {
            Assert.ThrowsException<ArgumentException>(() => D1WorkerSymbolQuerySource.FromJson("{\"schema\":1}"));
            Assert.ThrowsException<ArgumentException>(() => D1WorkerSymbolQuerySource.FromJson(new string(' ', 9000)));
        }
    }
}
