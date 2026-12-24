using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.VercelKVOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EdgeStorage.ProtocolTests
{
    // Ownership controls only. No hosted/native storage qualification.
    [TestClass]
    public class VercelKvOwnershipTests
    {
        [TestMethod]
        public async Task Final_disposal_closes_owned_client_but_preserves_borrowed_handler()
        {
            using var handler = new OwnershipHandler();
            var backend = new UpstashRestBackend("https://kv.invalid", "test-only", handler);
            backend.Dispose();
            backend.Dispose();
            await Assert.ThrowsExceptionAsync<ObjectDisposedException>(() => backend.VerifyAsync());
            Assert.AreEqual(0, handler.Requests);
            Assert.AreEqual(0, handler.Disposals);
        }

        [TestMethod]
        public async Task Deactivation_is_reversible_and_final_provider_disposal_is_terminal()
        {
            using var handler = new OwnershipHandler();
            var backend = new UpstashRestBackend("https://kv.invalid", "test-only", handler);
            var provider = new VercelKVOASIS.VercelKVOASIS(backend);
            Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
            Assert.IsFalse((await provider.DeActivateProviderAsync()).IsError);
            Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
            var sentBeforeDisposal = handler.Requests;
            Assert.IsTrue(sentBeforeDisposal >= 2, "Each activation reaches the store.");
            ((IDisposable)provider).Dispose();
            ((IDisposable)provider).Dispose();
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.AreEqual(sentBeforeDisposal, handler.Requests);
            Assert.AreEqual(0, handler.Disposals);
        }

        private sealed class OwnershipHandler : HttpMessageHandler
        {
            public int Requests;
            public int Disposals;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"result\":\"PONG\"}")
                });
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing) Disposals++;
                base.Dispose(disposing);
            }
        }
    }
}
