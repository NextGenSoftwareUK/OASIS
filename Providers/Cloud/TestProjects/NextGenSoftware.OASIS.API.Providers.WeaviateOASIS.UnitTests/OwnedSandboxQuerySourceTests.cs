using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.UnitTests
{
    /// <summary>
    /// The read-only sandbox source points at a fixed compose host that does not exist here, so activation must report an error
    /// and leave the provider inactive. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class OwnedSandboxQuerySourceTests
    {
        private static ICosmicReadOnlyQueryActivation Source() =>
            (ICosmicReadOnlyQueryActivation)(object)global::NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.WeaviateOASIS.ForOwnedSandboxQueries(new System.Net.Http.HttpClient(), new string('a', 64), Guid.NewGuid());

        [TestMethod]
        public async Task Activation_WithoutTheSandboxHost_IsAnErrorNotASuccess()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var result = await Source().ActivateQuerySourceAsync(timeout.Token);
            Assert.IsTrue(result.IsError, result.Message);
            Assert.IsFalse(result.Result);
        }

        [TestMethod]
        public async Task Activation_WhenAlreadyCancelled_DoesNotSucceed()
        {
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                var result = await Source().ActivateQuerySourceAsync(cancelled.Token);
                Assert.IsTrue(result.IsError, result.Message);
                Assert.IsFalse(result.Result);
            }
            catch (OperationCanceledException) { /* cancellation surfaced as the standard exception is also a refusal */ }
        }
    }
}
