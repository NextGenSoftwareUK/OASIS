using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.CouchDBOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.IntegrationTests
{
    /// <summary>Runs against a real engine. A missing engine fails in setup; saved values are checked through a second, fresh provider.</summary>
    [TestClass]
    public class CouchDBOASISIntegrationTests
    {
        private CouchDBOASIS _provider = null!;
        private static readonly string connStr = Environment.GetEnvironmentVariable("COUCHDB_URL") ?? "http://localhost:5984";

        private static CouchDBOASIS Create() => new CouchDBOASIS(connStr, Environment.GetEnvironmentVariable("COUCHDB_USER") ?? "admin", Environment.GetEnvironmentVariable("COUCHDB_PASS") ?? "password");

        private static async Task<CouchDBOASIS> ActivatedAsync()
        {
            var provider = Create();
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, "CouchDBOASIS engine is not available: " + activation.Message);
            Assert.IsTrue(provider.IsProviderActivated, "CouchDBOASIS engine is not available.");
            return provider;
        }

        [TestInitialize]
        public async Task Setup() => _provider = await ActivatedAsync();

        private async Task ReconnectAsync()
        {
            await _provider.DeActivateProviderAsync();
            _provider = await ActivatedAsync();
        }

        [TestMethod]
        public async Task SaveAvatar_IsStoredAndReadBackAfterAFreshLoad()
        {
            var marker = "couchdb-" + Guid.NewGuid().ToString("N");
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = marker, Email = marker + "@test.local" };
            var saved = await _provider.SaveAvatarAsync(avatar);
            Assert.IsFalse(saved.IsError, saved.Message);

            await ReconnectAsync();
            var loaded = await _provider.LoadAvatarAsync(avatar.Id);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            Assert.IsNotNull(loaded.Result, loaded.Message);
            Assert.AreEqual(avatar.Id, loaded.Result!.Id);
            Assert.AreEqual(marker, loaded.Result.Username);
            Assert.AreEqual(marker + "@test.local", loaded.Result.Email);
        }

        [TestMethod]
        public async Task SaveHolon_IsStoredAndReadBackAfterAFreshLoad()
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = "couchdb holon " + Guid.NewGuid().ToString("N") };
            var name = holon.Name;
            var saved = await _provider.SaveHolonAsync(holon);
            Assert.IsFalse(saved.IsError, saved.Message);

            await ReconnectAsync();
            var loaded = await _provider.LoadHolonAsync(holon.Id);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            Assert.IsNotNull(loaded.Result, loaded.Message);
            Assert.AreEqual(holon.Id, loaded.Result!.Id);
            Assert.AreEqual(name, loaded.Result.Name);
        }

        [TestMethod]
        public async Task LoadAvatar_MissingId_IsReportedNotFound()
        {
            var result = await _provider.LoadAvatarAsync(Guid.NewGuid());
            AssertNotFound(result);
        }

        [TestMethod]
        public async Task LoadHolon_MissingId_IsReportedNotFound()
        {
            var result = await _provider.LoadHolonAsync(Guid.NewGuid());
            AssertNotFound(result);
        }

        // A transport failure is an error without RecordNotFound, so it cannot pass as absence.
        private static void AssertNotFound<T>(OASISResult<T> result) where T : class
        {
            Assert.IsNull(result.Result);
            Assert.IsFalse(result.IsLoaded);
            Assert.IsTrue(!result.IsError || result.ErrorCode == OASISResultErrorCodes.RecordNotFound, result.Message);
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (_provider != null && _provider.IsProviderActivated)
                _provider.DeActivateProvider();
        }
    }
}
