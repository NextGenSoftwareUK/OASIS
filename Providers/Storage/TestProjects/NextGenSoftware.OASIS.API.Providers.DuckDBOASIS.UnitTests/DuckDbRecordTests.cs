using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.DuckDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.DuckDBOASIS.UnitTests;

/// <summary>Saving, loading, listing and deleting records in a real DuckDB file.</summary>
[TestClass]
public class DuckDbRecordTests
{
    private string _folder = null!;
    private DuckDBOASIS _provider = null!;

    [TestInitialize]
    public async Task Start()
    {
        _folder = Directory.CreateTempSubdirectory("oasis-duckdb-").FullName;
        _provider = new DuckDBOASIS("Data Source=" + Path.Combine(_folder, "records.duckdb"));
        var activated = await _provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
    }

    [TestCleanup]
    public async Task Stop()
    {
        await _provider.DeActivateProviderAsync();
        Directory.Delete(_folder, true);
    }

    [TestMethod]
    public async Task A_holon_is_saved_loaded_listed_and_deleted()
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = "stored" };

        var saved = await _provider.SaveHolonAsync(holon);
        Assert.IsFalse(saved.IsError, saved.Message);
        Assert.AreEqual(1, saved.SavedCount);
        var loaded = await _provider.LoadHolonAsync(holon.Id);
        Assert.AreEqual("stored", loaded.Result.Name);
        Assert.IsTrue((await _provider.LoadAllHolonsAsync()).Result.Any(h => h.Id == holon.Id));

        var deleted = await _provider.DeleteHolonAsync(holon.Id);
        Assert.IsFalse(deleted.IsError, deleted.Message);
        Assert.IsTrue((await _provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
        Assert.IsTrue((await _provider.LoadHolonAsync(Guid.NewGuid())).IsError);
    }

    [TestMethod]
    public async Task An_avatar_is_saved_loaded_listed_and_deleted()
    {
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "duck", Email = "duck@example.invalid" };

        var saved = await _provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(saved.IsError, saved.Message);
        Assert.AreEqual("duck", (await _provider.LoadAvatarAsync(avatar.Id)).Result.Username);
        Assert.AreEqual(avatar.Id, (await _provider.LoadAvatarByUsernameAsync("duck")).Result.Id);
        Assert.IsTrue((await _provider.LoadAllAvatarsAsync()).Result.Any(a => a.Id == avatar.Id));

        var deleted = await _provider.DeleteAvatarAsync(avatar.Id, softDelete: false);
        Assert.IsFalse(deleted.IsError, deleted.Message);
        Assert.IsTrue((await _provider.LoadAvatarAsync(avatar.Id)).IsError);
        Assert.IsTrue((await _provider.LoadAvatarByUsernameAsync("nobody")).IsError);
        Assert.IsTrue((await _provider.DeleteAvatarAsync(avatar.Id, softDelete: false)).IsError);
    }
}
