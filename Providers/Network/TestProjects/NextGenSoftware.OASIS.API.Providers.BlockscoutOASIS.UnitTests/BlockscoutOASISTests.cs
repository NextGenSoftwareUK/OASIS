using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS.UnitTests
{
    [TestClass]
    public class BlockscoutOASISTests
    {
        private const string Unreachable = "http://127.0.0.1:1/api/v2";
        private const string Owner = "6f1c2f8e-5a43-4c8e-9a51-0d7d3c1f2b11";
        private const string Address = "0x00000000219ab540356cbb839cbe05303d7705fa";

        private static string Config(string apiUrl = "https://eth.blockscout.com/api/v2/", string address = Address, string extra = "") =>
            $"{{\"schema\":1,\"apiUrl\":\"{apiUrl}\",\"addresses\":[\"{address}\"],\"sourceOwner\":\"{Owner}\"{extra}}}";

        [TestMethod]
        public void Declares_blockscout_network_provider_with_blockchain_capability()
        {
            var provider = new BlockscoutOASIS(Unreachable);
            Assert.AreEqual(ProviderType.BlockscoutOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
            Assert.IsTrue(provider.ProviderCapabilities.Exists(c => c.Value == ProviderCategory.Blockchain));
        }

        [TestMethod]
        public async Task Unreachable_explorer_fails_activation()
        {
            var result = await new BlockscoutOASIS(Unreachable).ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            StringAssert.Contains(result.Message, "Blockscout activation failed");
        }

        [TestMethod]
        public async Task Unreachable_explorer_is_an_error_for_address_block_and_search_reads()
        {
            var provider = new BlockscoutOASIS(Unreachable);
            var avatar = await provider.LoadAvatarByProviderKeyAsync(Address);
            Assert.IsTrue(avatar.IsError);
            Assert.IsNull(avatar.Result);
            var block = await provider.LoadHolonAsync("1");
            Assert.IsTrue(block.IsError);
            Assert.IsNull(block.Result);
            var search = await provider.SearchAsync(new SearchParams());
            Assert.IsTrue(search.IsError);
        }

        [TestMethod]
        public async Task Writes_and_deletes_are_refused_as_read_only()
        {
            var provider = new BlockscoutOASIS(Unreachable);
            var save = await provider.SaveHolonAsync(new Holon { Name = "x" });
            Assert.IsTrue(save.IsError);
            StringAssert.Contains(save.Message, "read-only");
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.ImportAsync(new[] { new Holon() })).IsError);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
        }

        [TestMethod]
        public void Public_query_configuration_accepts_the_exact_anonymous_schema()
        {
            using var provider = BlockscoutOASIS.FromPublicQueryConfiguration(Config());
            Assert.AreEqual(ProviderType.BlockscoutOASIS, provider.QueryProviderType);
            Assert.IsNotNull(provider.QueryCapabilities);
        }

        [TestMethod]
        public void Public_query_configuration_rejects_unknown_fields_and_bad_sources()
        {
            Assert.ThrowsException<ArgumentException>(() => BlockscoutOASIS.FromPublicQueryConfiguration(Config(extra: ",\"apiKey\":\"k\"")));
            Assert.ThrowsException<ArgumentException>(() => BlockscoutOASIS.FromPublicQueryConfiguration(Config(apiUrl: "http://eth.blockscout.com/api/v2/")));
            Assert.ThrowsException<ArgumentException>(() => BlockscoutOASIS.FromPublicQueryConfiguration(Config(apiUrl: "https://eth.blockscout.com/api/v1/")));
            Assert.ThrowsException<ArgumentException>(() => BlockscoutOASIS.FromPublicQueryConfiguration(null));
        }

        [TestMethod]
        public void Public_query_configuration_requires_canonical_lowercase_addresses()
        {
            Assert.ThrowsException<ArgumentException>(() => BlockscoutOASIS.FromPublicQueryConfiguration(Config(address: "0x00000000219ab540356cBB839Cbe05303d7705Fa")));
            Assert.ThrowsException<ArgumentException>(() => BlockscoutOASIS.FromPublicQueryConfiguration(Config(address: "0x1234")));
        }

        /// <summary>Reads Ethereum mainnet block 1 from the public Blockscout explorer.</summary>
        [TestMethod, TestCategory("Live")]
        public async Task Live_explorer_activates_and_returns_mainnet_block_one()
        {
            var provider = new BlockscoutOASIS();
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, activation.Message);
            var block = await provider.LoadHolonAsync("1");
            Assert.IsFalse(block.IsError, block.Message);
            Assert.AreEqual("0x88e96d4537bea4d9c05d12549907b32561d3bf31f45aae734cdc119f13406cb6", block.Result.MetaData["hash"]);
        }
    }
}
