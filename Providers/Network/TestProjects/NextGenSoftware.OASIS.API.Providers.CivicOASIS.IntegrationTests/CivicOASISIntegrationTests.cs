using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.CivicOASIS.IntegrationTests
{
    /// <summary>Real calls to the Civic GatewayToken contract on public Polygon and Ethereum RPCs.</summary>
    [TestClass]
    public class CivicOASISIntegrationTests
    {
        private const string NoPassWallet = "0x1111111111111111111111111111111111111111";
        private static readonly Guid Owner = Guid.Parse("4b0e9a52-61a3-4f0b-8c55-2f7e1d9c3a10");

        [TestMethod]
        public async Task Unreachable_rpc_fails_activation()
        {
            var provider = new CivicOASIS(new[] { new CivicDeployment("local", "http://127.0.0.1:1", "0xF65b6396dF6B7e2D8a6270E3AB6c7BB08BAEF22E") });
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_mainnet_deployments_activate()
        {
            var provider = new CivicOASIS();
            var result = await provider.ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(provider.IsProviderActivated);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_address_without_a_contract_is_rejected_at_activation()
        {
            var provider = new CivicOASIS(new[] { new CivicDeployment("polygon", "https://polygon-bor-rpc.publicnode.com", NoPassWallet) });
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "no contract");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_wallet_without_passes_has_no_pass_on_any_network()
        {
            var provider = new CivicOASIS();
            foreach (var network in new[] { CivicOASIS.CaptchaNetwork, CivicOASIS.UniquenessNetwork })
            {
                var verify = await provider.VerifyPassAsync(NoPassWallet, network);
                Assert.IsFalse(verify.IsError, verify.Message);
                Assert.IsFalse(verify.Result);
                var passes = await provider.GetPassesAsync(NoPassWallet, network);
                Assert.IsFalse(passes.IsError, passes.Message);
                Assert.AreEqual(0, passes.Result.Count);
            }
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_network_catalogue_cql_returns_the_reviewed_network_names()
        {
            using var source = CivicNetworkQuerySource.ForReviewedTeachingCatalogue(Owner);
            var activated = await source.ActivateQuerySourceAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            var networks = new[] { 1, 4, 10 };
            var ids = networks.Select(n => CivicNetworkQuerySource.LogicalId(Owner, n)).ToArray();
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.CivicOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Owner, ProviderType.CivicOASIS, ids).Result).Result
                .Where(row => ids.Contains(row.Id)).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.CivicOASIS,
                new[] { new CosmicQueryTarget(ProviderType.CivicOASIS, source.QueryCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            OASISResult<IReadOnlyList<IHolon>> rows = await source.ExecuteCosmicQueryAsync(plan.Result);
            Assert.IsFalse(rows.IsError, rows.Exception?.ToString() ?? rows.Message);
            CollectionAssert.AreEquivalent(ids, rows.Result.Select(r => r.Id).ToArray());
            var names = networks.Select(CivicNetworkQuerySource.ReviewedNetworkName).ToArray();
            foreach (var row in rows.Result)
                Assert.IsTrue(row.MetaData.Values.Any(v => names.Contains(v?.ToString())), "each row must carry its reviewed network name");
        }
    }
}
