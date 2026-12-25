using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

[TestClass]
public class PostgreSqlMetadataLookupNativeTests
{
    [TestMethod]
    public async Task MetadataLookupFiltersInTheDatabaseAndKeepsTheMatchingRulesAndChildren()
    {
        var provider = PostgreSQLOASISTestFactory.Create();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        var marker = Guid.NewGuid().ToString("N");
        var text = new Holon { Id = Guid.NewGuid(), Name = "text", MetaData = new Dictionary<string, object> { ["marker"] = marker, ["rank"] = "1" } };
        var number = new Holon { Id = Guid.NewGuid(), Name = "number", MetaData = new Dictionary<string, object> { ["marker"] = marker, ["rank"] = 2 } };
        var child = new Holon { Id = Guid.NewGuid(), Name = "child", ParentHolonId = text.Id };
        foreach (var holon in new[] { text, number, child })
        {
            var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        var all = await provider.LoadHolonsByMetaDataAsync("marker", marker);
        Assert.IsFalse(all.IsError, all.Message);
        CollectionAssert.AreEquivalent(new[] { text.Id, number.Id }, all.Result.Select(row => row.Id).ToArray());
        Assert.AreEqual(child.Id, all.Result.Single(row => row.Id == text.Id).Children.Single().Id);

        var numeric = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string> { ["marker"] = marker, ["rank"] = "2" },
            MetaKeyValuePairMatchMode.All, loadChildren: false);
        Assert.IsFalse(numeric.IsError, numeric.Message);
        Assert.AreEqual(number.Id, numeric.Result.Single().Id);

        foreach (var holon in new[] { child, text, number })
            await provider.DeleteHolonAsync(holon.Id);
    }
}
