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

namespace NextGenSoftware.OASIS.API.Providers.SubqueryOASIS.IntegrationTests
{
    /// <summary>Real calls to the public SubQuery dictionary and to a SubQuery GraphQL project.</summary>
    [TestClass]
    public class SubqueryOASISIntegrationTests
    {
        private static readonly Guid Owner = Guid.Parse("0b05ec72-ce47-49f4-8439-d29d978877bc");
        private static readonly long[] Heights = { 400000000, 400000002, 400000003 };

        [TestMethod]
        public async Task Unreachable_graphql_project_fails_activation_and_reads()
        {
            var provider = new SubqueryOASIS("http://127.0.0.1:1/");
            var activation = await provider.ActivateProviderAsync();
            Assert.IsTrue(activation.IsError);
            Assert.IsFalse(activation.Result);
            var avatar = await provider.LoadAvatarByProviderKeyAsync("5GrwvaEF5zXb26Fz9rcQpDWS57CtERHpNehXCPcNoHGKutQY");
            Assert.IsTrue(avatar.IsError);
            Assert.IsNull(avatar.Result);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_public_dictionary_returns_the_configured_block_matches()
        {
            using var source = SubqueryDictionaryBlockQuerySource.ForReviewedTeachingCatalogue(Owner);
            var activated = await source.ActivateQuerySourceAsync();
            Assert.IsFalse(activated.IsError, activated.Exception?.ToString() ?? activated.Message);
            var ids = Heights.Select(h => SubqueryDictionaryBlockQuerySource.LogicalId(Owner, h)).ToArray();
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.SubqueryOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Owner, ProviderType.SubqueryOASIS, ids).Result).Result
                .Where(row => ids.Contains(row.Id)).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.SubqueryOASIS,
                new[] { new CosmicQueryTarget(ProviderType.SubqueryOASIS, source.QueryCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            OASISResult<IReadOnlyList<IHolon>> rows = await source.ExecuteCosmicQueryAsync(plan.Result);
            Assert.IsFalse(rows.IsError, rows.Exception?.ToString() ?? rows.Message);
            CollectionAssert.AreEquivalent(ids, rows.Result.Select(r => r.Id).ToArray());
            foreach (var row in rows.Result)
                Assert.AreEqual(SubqueryDictionaryBlockQuerySource.ReportedGenesis, row.MetaData["SubqueryReportedGenesisHash"].ToString());
        }

        /// <summary>The provider's default GraphQL project must answer the _metadata activation query.</summary>
        [TestMethod, TestCategory("Live")]
        public async Task Live_default_graphql_project_activates()
        {
            var result = await new SubqueryOASIS().ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(result.Result);
        }
    }
}
