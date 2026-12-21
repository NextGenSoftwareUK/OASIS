using System;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.UnitTests
{
    [TestClass]
    public class EigenLayerConfigureEvmTests
    {
        private const string Rpc = "http://127.0.0.1:8545";
        // Foundry/anvil's published first test key.
        private const string Key = "0xac0974bec39a17e36ba4a6b4d238ff944bacb478cbed5efcae784d7bf4f2ff80";
        private const string Contract = "0x5FbDB2315678afecb367f032d93F642f64180aa3";

        [DataTestMethod]
        [DataRow("", Key, Contract, 31337)]
        [DataRow(Rpc, "", Contract, 31337)]
        [DataRow(Rpc, Key, "", 31337)]
        [DataRow(Rpc, Key, Contract, 0)]
        public void ConfigureEvmRejectsMissingSettings(string rpc, string key, string contract, int chainId)
        {
            var provider = new global::NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS();
            Assert.ThrowsException<ArgumentException>(() => provider.ConfigureEvm(rpc, key, contract, new BigInteger(chainId)));
        }

        [TestMethod]
        public void ConfigureEvmReturnsTheSameProvider()
        {
            var provider = new global::NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS();
            Assert.AreSame(provider, provider.ConfigureEvm(Rpc, Key, Contract, 31337));
        }
    }
}
