using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.FirebaseOASIS;

namespace NextGenSoftware.OASIS.API.Providers.FirebaseOASIS.UnitTests
{
    /// <summary>A database that cannot be reached is reported as an error, never as an empty success.</summary>
    [TestClass]
    public class FirebaseUnreachableTests
    {
        // Nothing listens on port 1, so every request fails at the socket.
        private static FirebaseOASIS Unreachable()
            => new FirebaseOASIS("http://127.0.0.1:1/", "token", new HttpClient(), "namespace");

        [TestMethod]
        public void ActivationFailsAndLeavesTheProviderDeactivated()
        {
            var provider = Unreachable();

            var result = provider.ActivateProvider();

            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task SearchAndMetadataQueriesReportTheFailure()
        {
            var provider = Unreachable();

            Assert.IsTrue((await provider.SearchAsync(new SearchParams())).IsError);
            Assert.IsTrue((await provider.LoadHolonsByMetaDataAsync("key", "value")).IsError);
            Assert.IsTrue((await provider.LoadHolonsByMetaDataAsync(
                new Dictionary<string, string> { ["key"] = "value" }, MetaKeyValuePairMatchMode.Any)).IsError);
        }

        [TestMethod]
        public async Task ExportsReportTheFailure()
        {
            var provider = Unreachable();

            Assert.IsTrue((await provider.ExportAllAsync()).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByIdAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByUsernameAsync("nobody")).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByEmailAsync("nobody@example.invalid")).IsError);
        }
    }
}
