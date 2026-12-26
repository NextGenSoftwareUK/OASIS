using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests
{
    [TestClass]
    public class PostgreSqlBatchReadNativeTests
    {
        [TestMethod]
        public async Task BatchReadsReturnExactlyTheRequestedIdsAndChildren()
        {
            var provider = PostgreSQLOASISTestFactory.Create();
            var active = provider.ActivateProvider();
            Assert.IsFalse(active.IsError, active.Message);
            var root = new Holon { Id = Guid.NewGuid(), Name = "root" };
            var child = new Holon { Id = Guid.NewGuid(), Name = "child", ParentHolonId = root.Id };
            var grandchild = new Holon { Id = Guid.NewGuid(), Name = "grandchild", ParentHolonId = child.Id };
            var unrelated = new Holon { Id = Guid.NewGuid(), Name = "unrelated" };
            foreach (var holon in new[] { root, child, grandchild, unrelated })
            {
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                Assert.IsFalse(saved.IsError, saved.Message);
            }

            var byIds = await provider.LoadHolonsByIdsAsync(new[] { child.Id, grandchild.Id, Guid.NewGuid() });
            var byParents = await provider.LoadHolonsForParentsAsync(new[] { root.Id, child.Id }, HolonType.All);

            Assert.IsFalse(byIds.IsError, byIds.Message);
            CollectionAssert.AreEquivalent(new[] { "child", "grandchild" }, byIds.Result.Select(row => row.Name).ToArray());
            Assert.IsFalse(byParents.IsError, byParents.Message);
            CollectionAssert.AreEquivalent(new[] { "child", "grandchild" }, byParents.Result.Select(row => row.Name).ToArray());
        }
    }
}
