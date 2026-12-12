using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Serialization;

namespace GraphPlanConsumerModels
{
    /// <summary>A consumer's own Holon subclass: outside the OASIS namespaces the storage binder admits.</summary>
    public class ConsumerHolon : Holon { public string ConsumerOnly { get; set; } = "consumer"; }
}

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests
{
    public class OasisSubHolon : Holon { }

    [TestClass]
    public class ConsumerSubclassProjectionTests
    {
        // Regression: a consumer subclass root with a consumer child kept "$type" and the read binder refused the save.
        [DataTestMethod][DataRow(false)][DataRow(true)]
        public void ConsumerSubclassNodesProjectToTheCanonicalHolon(bool viaSave)
        {
            var root = new GraphPlanConsumerModels.ConsumerHolon { Name = "consumer-root" };
            root.Children.Add(new GraphPlanConsumerModels.ConsumerHolon { Name = "consumer-child" });
            var graph = viaSave ? HolonGraphWritePlan.CreateForSave(new[] { root }, true, true, 0, 0)
                : HolonGraphWritePlan.Create(new[] { root }, true, true, 0, 0);
            Assert.AreEqual(2, graph.Nodes.Count);
            Assert.AreEqual(typeof(Holon), graph.Nodes[0].Snapshot.GetType());
            Assert.AreEqual(typeof(Holon), graph.Nodes[1].Snapshot.GetType());
            CollectionAssert.AreEqual(new[] { "consumer-root", "consumer-child" }, graph.Nodes.Select(node => node.Snapshot.Name).ToArray());
            Assert.IsFalse(StoredRecordJson.Serialize(graph.Nodes[1].Snapshot).Contains("GraphPlanConsumerModels", StringComparison.Ordinal));
        }

        [TestMethod]
        public void OasisSubclassKeepsItsStoredType()
        {
            Assert.IsTrue(StoredRecordJson.IsStorableType(typeof(OasisSubHolon)));
            Assert.IsFalse(StoredRecordJson.IsStorableType(typeof(GraphPlanConsumerModels.ConsumerHolon)));
            var graph = HolonGraphWritePlan.Create(new[] { new OasisSubHolon { Name = "oasis-sub" } }, true, true, 0, 0);
            Assert.AreEqual(typeof(OasisSubHolon), graph.Nodes[0].Snapshot.GetType());
        }
    }
}
