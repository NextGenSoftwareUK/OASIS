using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests
{
    /// <summary>Core writes the inventory operation ledger and this provider reads it for the Edge copy of the avatar.</summary>
    [TestClass]
    public class MongoInventoryLedgerTests
    {
        private const string LedgerKey = "Inventory.OperationLedger.v1";

        private static OASISResult<IInventoryItem> Add(IAvatarDetail detail, IInventoryItem item, Guid operationId)
        {
            var add = typeof(AvatarManager).GetMethod("ApplyInventoryAddition", BindingFlags.NonPublic | BindingFlags.Static);
            return (OASISResult<IInventoryItem>)add.Invoke(null, new object[] { detail, item, operationId, false });
        }

        private static AvatarDetail NewDetail() => new AvatarDetail
        {
            Id = Guid.NewGuid(), Username = "player",
            Inventory = new List<IInventoryItem>(), MetaData = new Dictionary<string, object>()
        };

        private static InventoryItem Ammo() => new InventoryItem { Name = "Ammo", GameSource = "ODOOM", Quantity = 1, Stack = true };

        [TestMethod]
        public void TheEdgeCopyListsTheAppliedKey()
        {
            var detail = NewDetail();
            var key = Guid.NewGuid();
            Assert.IsFalse(Add(detail, Ammo(), key).IsError);

            var projection = MongoDBOASIS.CreateEdgeAvatarDetailProjection(DataHelper.ConvertOASISAvatarDetailToMongoEntity(detail));

            CollectionAssert.Contains(projection.AppliedOperationIds.ToArray(), key);
        }

        [TestMethod]
        public void TheNewest200KeysAreKeptInOrder()
        {
            var detail = NewDetail();
            var keys = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray();
            foreach (var key in keys)
                Add(detail, Ammo(), key);

            var kept = JObject.Parse((string)detail.MetaData[LedgerKey]).Properties().Select(x => Guid.Parse(x.Name)).ToArray();

            CollectionAssert.AreEqual(keys.Skip(1).ToArray(), kept);
        }

        [TestMethod]
        public void AResendAfterTheItemWasUsedSucceedsAndAddsNothing()
        {
            var detail = NewDetail();
            var key = Guid.NewGuid();
            Add(detail, Ammo(), key);
            detail.Inventory.Clear();

            Assert.IsFalse(Add(detail, Ammo(), key).IsError);
            Assert.AreEqual(0, detail.Inventory.Count);
        }
    }
}
