using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

[TestClass]
public class SecondaryIndexTests
{
    private static Holon WithColour(string colour, Guid owner = default) => new()
    {
        Id = Guid.NewGuid(), CreatedByAvatarId = owner, MetaData = new Dictionary<string, object> { ["colour"] = colour }
    };

    private static async Task<TestProvider> Activated(InMemoryBackend backend)
    {
        var provider = new TestProvider(backend);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        return provider;
    }

    private static async Task<Guid[]> Colour(TestProvider provider, string colour)
    {
        var result = await provider.LoadHolonsByMetaDataAsync("colour", colour, loadChildren: false);
        Assert.IsFalse(result.IsError, result.Message);
        return result.Result.Select(holon => holon.Id).ToArray();
    }

    [TestMethod]
    public async Task Metadata_lookup_reads_only_indexed_records_once_the_index_is_complete()
    {
        var backend = new InMemoryBackend(); var provider = await Activated(backend);
        var red = WithColour("red");
        Assert.IsFalse((await provider.SaveHolonAsync(red)).IsError);
        for (var i = 0; i < 20; i++) Assert.IsFalse((await provider.SaveHolonAsync(WithColour("blue"))).IsError);
        CollectionAssert.AreEqual(new[] { red.Id }, await Colour(provider, "red"));
        backend.GetCalls = 0;
        CollectionAssert.AreEqual(new[] { red.Id }, await Colour(provider, "red"));
        Assert.AreEqual(1, backend.GetCalls);
        Assert.IsFalse(backend.Items.Keys.Any(key => key.Contains("red") || key.Contains("colour")));
    }

    [TestMethod]
    public async Task Records_saved_before_indexing_are_indexed_by_activation()
    {
        var backend = new InMemoryBackend();
        var holon = WithColour("red");
        Assert.IsFalse((await new TestProvider(backend).SaveHolonAsync(holon)).IsError);
        foreach (var key in backend.Items.Keys.Where(key => key.StartsWith("oasis/index-", StringComparison.Ordinal)).ToList())
            backend.Items.TryRemove(key, out _);
        // A provider that was never activated refuses the lookup: it neither reads the whole collection nor writes.
        var before = backend.Items.Count;
        var refused = await new TestProvider(backend, activated: false).LoadHolonsByMetaDataAsync("colour", "red", loadChildren: false);
        Assert.IsTrue(refused.IsError);
        StringAssert.Contains(refused.Message, "must be activated");
        Assert.AreEqual(before, backend.Items.Count);
        CollectionAssert.AreEqual(new[] { holon.Id }, await Colour(await Activated(backend), "red"));
        Assert.IsTrue(backend.Items.ContainsKey("oasis/index-state/holon-2"));
    }

    [TestMethod]
    public async Task Changed_and_deleted_records_leave_the_old_index_entry()
    {
        var backend = new InMemoryBackend(); var provider = await Activated(backend);
        var holon = WithColour("red");
        Assert.IsFalse((await provider.SaveHolonAsync(holon)).IsError);
        holon.MetaData["colour"] = "green";
        Assert.IsFalse((await provider.SaveHolonAsync(holon)).IsError);
        Assert.AreEqual(0, (await Colour(provider, "red")).Length);
        CollectionAssert.AreEqual(new[] { holon.Id }, await Colour(provider, "green"));
        Assert.AreEqual(1, backend.Items.Keys.Count(key => key.StartsWith("oasis/index-meta/", StringComparison.Ordinal)));
        Assert.IsFalse((await provider.DeleteHolonAsync(holon.Id)).IsError);
        Assert.AreEqual(0, backend.Items.Keys.Count(key => key.StartsWith("oasis/index-meta/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Typed_holon_lookup_reads_only_that_type()
    {
        var backend = new InMemoryBackend(); var provider = await Activated(backend);
        var player = new Holon { Id = Guid.NewGuid(), HolonType = HolonType.Player };
        Assert.IsFalse((await provider.SaveHolonAsync(player)).IsError);
        for (var i = 0; i < 10; i++) Assert.IsFalse((await provider.SaveHolonAsync(WithColour("blue"))).IsError);
        backend.GetCalls = 0;
        var found = await provider.LoadAllHolonsAsync(HolonType.Player, loadChildren: false);
        CollectionAssert.AreEqual(new[] { player.Id }, found.Result.Select(holon => holon.Id).ToArray());
        Assert.AreEqual(1, backend.GetCalls);
        Assert.IsFalse((await provider.DeleteHolonAsync(player.Id)).IsError);
        Assert.IsFalse(backend.Items.Keys.Any(key => key.StartsWith("oasis/index-type/", StringComparison.Ordinal)));
    }

    [DataTestMethod]
    [DataRow(false)] [DataRow(true)]
    public async Task Historical_lookups_use_indexes_after_values_change(bool rebuilt)
    {
        var backend = new InMemoryBackend(); var provider = await Activated(backend);
        provider.IsVersionControlEnabled = true;
        var oldParent = Guid.NewGuid();
        var holon = WithColour("red");
        holon.ParentHolonId = oldParent; holon.HolonType = HolonType.Player;
        Assert.IsFalse((await provider.SaveHolonAsync(holon)).IsError);
        holon.ParentHolonId = Guid.NewGuid(); holon.HolonType = HolonType.Avatar; holon.MetaData["colour"] = "green";
        Assert.IsFalse((await provider.SaveHolonAsync(holon)).IsError);
        for (var i = 0; i < 10; i++) Assert.IsFalse((await provider.SaveHolonAsync(WithColour("blue"))).IsError);
        if (rebuilt)
        {
            // A store written before these entries existed: activation indexes its archived versions too.
            foreach (var key in backend.Items.Keys.Where(key => key.StartsWith("oasis/index-", StringComparison.Ordinal)).ToList())
                backend.Items.TryRemove(key, out _);
            provider = await Activated(backend);
        }
        backend.GetCalls = 0;
        var children = await provider.LoadHolonsForParentAsync(oldParent, loadChildren: false, version: 1);
        var byMeta = await provider.LoadHolonsByMetaDataAsync("colour", "red", loadChildren: false, version: 1);
        var byType = await provider.LoadAllHolonsAsync(HolonType.Player, loadChildren: false, version: 1);
        foreach (var result in new[] { children, byMeta, byType })
        {
            Assert.IsFalse(result.IsError, result.Message);
            CollectionAssert.AreEqual(new[] { holon.Id }, result.Result.Select(found => found.Id).ToArray());
        }
        // One current record and one archived version per lookup; the other ten records are never read.
        Assert.AreEqual(6, backend.GetCalls);
        Assert.IsFalse((await provider.DeleteHolonAsync(holon.Id)).IsError);
        Assert.IsFalse(backend.Items.Keys.Any(key => key.StartsWith("oasis/index-history/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task All_and_any_match_modes_intersect_and_union_the_index()
    {
        var backend = new InMemoryBackend(); var provider = await Activated(backend);
        var both = new Holon { Id = Guid.NewGuid(), MetaData = new Dictionary<string, object> { ["a"] = "1", ["b"] = "2" } };
        var one = new Holon { Id = Guid.NewGuid(), MetaData = new Dictionary<string, object> { ["a"] = "1" } };
        Assert.IsFalse((await provider.SaveHolonAsync(both)).IsError);
        Assert.IsFalse((await provider.SaveHolonAsync(one)).IsError);
        var pairs = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" };
        var all = await provider.LoadHolonsByMetaDataAsync(pairs, MetaKeyValuePairMatchMode.All, loadChildren: false);
        var any = await provider.LoadHolonsByMetaDataAsync(pairs, MetaKeyValuePairMatchMode.Any, loadChildren: false);
        CollectionAssert.AreEqual(new[] { both.Id }, all.Result.Select(holon => holon.Id).ToArray());
        CollectionAssert.AreEquivalent(new[] { both.Id, one.Id }, any.Result.Select(holon => holon.Id).ToArray());
    }

    [TestMethod]
    public async Task Refresh_token_and_owner_lookups_use_their_indexes()
    {
        var backend = new InMemoryBackend(); var provider = await Activated(backend);
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "indexed", Email = "indexed@example.invalid", ResetToken = "reset-value" };
        Assert.IsFalse((await provider.SaveAvatarAsync(avatar)).IsError);
        var mine = WithColour("red", avatar.Id);
        Assert.IsFalse((await provider.SaveHolonAsync(mine)).IsError);
        Assert.IsFalse((await provider.SaveHolonAsync(WithColour("red", Guid.NewGuid()))).IsError);
        var found = await provider.LoadAvatarByResetTokenAsync("reset-value");
        Assert.IsFalse(found.IsError, found.Message);
        Assert.AreEqual(avatar.Id, found.Result.Id);
        Assert.IsTrue((await provider.LoadAvatarByResetTokenAsync("another")).IsError);
        var owned = await provider.ExportAllDataForAvatarByIdAsync(avatar.Id);
        CollectionAssert.AreEqual(new[] { mine.Id }, owned.Result.Select(holon => holon.Id).ToArray());
        Assert.IsFalse(backend.Items.Keys.Any(key => key.Contains("reset-value")));
    }
}
