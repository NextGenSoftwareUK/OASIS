using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.GoldskyOASIS.UnitTests
{
    [TestClass]
    public class GoldskyOASISTests
    {
        private static GoldskyOASIS Provider() => new GoldskyOASIS("oasis-nonexistent-project-0000", "uniswap-v3", "v0.0.1");

        [TestMethod]
        public void Declares_goldsky_network_provider()
        {
            var provider = Provider();
            Assert.AreEqual(ProviderType.GoldskyOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Subgraph_writes_and_imports_are_refused_as_read_only()
        {
            var provider = Provider();
            var save = await provider.SaveHolonAsync(new Holon { Name = "x" });
            Assert.IsTrue(save.IsError);
            StringAssert.Contains(save.Message, "read-only");
            Assert.IsTrue((await provider.ImportAsync(new[] { new Holon() })).IsError);
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
        }

        [TestMethod]
        public async Task Deletes_are_refused()
        {
            var provider = Provider();
            Assert.IsTrue((await provider.DeleteHolonAsync("0xabc")).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync(Guid.NewGuid())).IsError);
        }

        [TestMethod]
        public async Task Guid_email_and_full_exports_are_refused()
        {
            var provider = Provider();
            Assert.IsTrue((await provider.LoadAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarsAsync()).IsError);
            var export = await provider.ExportAllAsync();
            Assert.IsTrue(export.IsError);
            StringAssert.Contains(export.Message, "requires an address");
        }

        /// <summary>The real Goldsky gateway answers HTTP 200 with a "Subgraph not found" body for an unknown project; that must not activate.</summary>
        [TestMethod, TestCategory("Live")]
        public async Task Live_unknown_subgraph_fails_activation()
        {
            var result = await Provider().ActivateProviderAsync();
            Assert.IsTrue(result.IsError, "an unknown subgraph must not activate");
            Assert.IsFalse(result.Result);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_unknown_subgraph_account_lookup_is_an_error()
        {
            var result = await Provider().LoadAvatarByProviderKeyAsync("0xd8da6bf26964af9d7eed9e03e53415d37aa96045");
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_configured_project_activates()
        {
            var project = Environment.GetEnvironmentVariable("GOLDSKY_PROJECT_ID");
            if (string.IsNullOrWhiteSpace(project))
                Assert.Fail("GOLDSKY_PROJECT_ID (and optionally GOLDSKY_SUBGRAPH, GOLDSKY_VERSION) must be set: this Live test must not be skipped.");
            var provider = new GoldskyOASIS(project,
                Environment.GetEnvironmentVariable("GOLDSKY_SUBGRAPH") ?? "uniswap-v3",
                Environment.GetEnvironmentVariable("GOLDSKY_VERSION") ?? "v0.0.1",
                Environment.GetEnvironmentVariable("GOLDSKY_API_KEY") ?? "");
            var result = await provider.ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(result.Result);
        }
    }
}
