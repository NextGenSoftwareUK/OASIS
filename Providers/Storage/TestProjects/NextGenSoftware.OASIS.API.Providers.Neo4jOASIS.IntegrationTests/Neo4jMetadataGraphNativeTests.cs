using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

[TestClass]
public class Neo4jMetadataGraphNativeTests
{
    [TestMethod]
    public async Task MetadataLookupLoadsEveryMatchesDescendantsByLevel()
    {
        var provider = Neo4jOASISTestFactory.CreateFromEnvironment();
        var activated = provider.ActivateProvider();
        Assert.IsFalse(activated.IsError, activated.Message);
        var marker = Guid.NewGuid().ToString("N");
        var roots = Enumerable.Range(0, 2).Select(_ => new Holon
            { Id = Guid.NewGuid(), Name = "root", MetaData = new Dictionary<string, object> { ["marker"] = marker } }).ToArray();
        var children = roots.Select(root => new Holon { Id = Guid.NewGuid(), Name = "child", ParentHolonId = root.Id }).ToArray();
        var grandchildren = children.Select(child => new Holon { Id = Guid.NewGuid(), Name = "grandchild", ParentHolonId = child.Id }).ToArray();
        foreach (var holon in roots.Concat(children).Concat(grandchildren))
        {
            var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        var loaded = await provider.LoadHolonsByMetaDataAsync("marker", marker);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        Assert.AreEqual(2, loaded.Result.Count());
        for (var i = 0; i < roots.Length; i++)
        {
            var child = loaded.Result.Single(row => row.Id == roots[i].Id).Children.Single();
            Assert.AreEqual(children[i].Id, child.Id);
            Assert.AreEqual(grandchildren[i].Id, child.Children.Single().Id);
        }

        foreach (var holon in grandchildren.Concat(children).Concat(roots))
            await provider.DeleteHolonAsync(holon.Id);
    }
}
