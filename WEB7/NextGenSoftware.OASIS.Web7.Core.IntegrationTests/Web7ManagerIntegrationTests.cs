using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.Web7.Core.Enums;
using NextGenSoftware.OASIS.Web7.Core.Managers;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.Core.IntegrationTests
{
    /// <summary>
    /// SymbiosisSessionManager and CollectiveConsciousnessManager on a real LocalFileOASIS store in a temporary folder: sessions
    /// belong to the manager's avatar, spaces to their creator and members, and the stored audit log stays bounded.
    /// </summary>
    [TestClass]
    public sealed class Web7ManagerIntegrationTests
    {
        private DirectoryInfo _folder;
        private LocalFileOASIS _store;
        private OASISDNA _dna;
        private OASISDNA _previousDna;

        [TestInitialize]
        public void Start()
        {
            _folder = Directory.CreateTempSubdirectory("oasis-web7-");
            _dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings() } };
            _previousDna = OASISBootLoader.OASISBootLoader.OASISDNA;
            OASISBootLoader.OASISBootLoader.OASISDNA = _dna;
            _store = new LocalFileOASIS(storageDirectory: _folder.FullName);
            Assert.IsFalse(_store.ActivateProviderAsync().Result.IsError);
            Assert.IsTrue(ProviderManager.Instance.RegisterProvider(_store), "Another test left a LocalFileOASIS provider registered.");
            Assert.IsFalse(ProviderManager.Instance.SetAndActivateCurrentStorageProvider(_store).IsError);
        }

        [TestCleanup]
        public void Stop()
        {
            ProviderManager.Instance.UnRegisterProvider(_store);
            OASISBootLoader.OASISBootLoader.OASISDNA = _previousDna;
            _folder.Delete(true);
        }

        private SymbiosisSessionManager Sessions(Guid avatarId) => new SymbiosisSessionManager(_store, avatarId, _dna);

        private CollectiveConsciousnessManager Spaces(Guid avatarId) => new CollectiveConsciousnessManager(_store, avatarId, _dna);

        private static List<BioSignalSample> Samples(int count, int values = 8) => Enumerable.Range(0, count)
            .Select(_ => new BioSignalSample { SignalType = BioSignalType.HRV, Channel = "chest", SampleRateHz = 4, Values = Enumerable.Range(0, values).Select(i => 800.0 + i % 3 * 10).ToList() })
            .ToList();

        private async Task<Guid> StartAsync(Guid owner, NextGenSoftware.OASIS.Web7.Core.Enums.RetentionMode retention = NextGenSoftware.OASIS.Web7.Core.Enums.RetentionMode.Ephemeral)
        {
            var started = await Sessions(owner).StartSessionAsync(true, retention);
            Assert.IsFalse(started.IsError, started.Message);
            Assert.AreEqual(owner, started.Result.AvatarId);
            return started.Result.Id;
        }

        [TestMethod]
        public async Task Session_IsOnlyReachableByItsOwner()
        {
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid sessionId = await StartAsync(owner);

            Assert.AreEqual(SymbiosisSessionManager.SessionNotFoundCode, (await Sessions(other).GetSessionAsync(sessionId)).ErrorCode);
            Assert.AreEqual(SymbiosisSessionManager.SessionNotFoundCode, (await Sessions(other).SubmitSignalsAsync(sessionId, Samples(1))).ErrorCode);
            Assert.AreEqual(SymbiosisSessionManager.SessionNotFoundCode, (await Sessions(other).EndSessionAsync(sessionId)).ErrorCode);
            Assert.AreEqual(SymbiosisSessionManager.SessionNotFoundCode, (await Sessions(Guid.Empty).GetSessionAsync(sessionId)).ErrorCode);

            var own = await Sessions(owner).GetSessionAsync(sessionId);
            Assert.IsFalse(own.IsError, own.Message);
            Assert.IsTrue(own.Result.IsActive);
        }

        [TestMethod]
        public async Task SignedOutManager_CannotStartASession()
        {
            Assert.IsTrue((await Sessions(Guid.Empty).StartSessionAsync(true)).IsError);
            Assert.IsTrue((await Spaces(Guid.Empty).CreateSpaceAsync("Room")).IsError);
        }

        [TestMethod]
        public async Task Signals_AreBounded()
        {
            Guid owner = Guid.NewGuid();
            Guid sessionId = await StartAsync(owner);

            Assert.IsTrue((await Sessions(owner).SubmitSignalsAsync(sessionId, Samples(SymbiosisSessionManager.MaxSamplesPerBatch + 1))).IsError);
            Assert.IsTrue((await Sessions(owner).SubmitSignalsAsync(sessionId, Samples(1, SymbiosisSessionManager.MaxValuesPerSample + 1))).IsError);
            List<BioSignalSample> notFinite = Samples(1);
            notFinite[0].Values[0] = double.NaN;
            Assert.IsTrue((await Sessions(owner).SubmitSignalsAsync(sessionId, notFinite)).IsError);
            List<BioSignalSample> longChannel = Samples(1);
            longChannel[0].Channel = new string('c', SymbiosisSessionManager.MaxChannelLength + 1);
            Assert.IsTrue((await Sessions(owner).SubmitSignalsAsync(sessionId, longChannel)).IsError);

            Assert.IsFalse((await Sessions(owner).SubmitSignalsAsync(sessionId, Samples(SymbiosisSessionManager.MaxSamplesPerBatch))).IsError);
        }

        [TestMethod]
        public async Task AuditLog_KeepsTheNewestEntriesAndCountsTheRest()
        {
            Guid owner = Guid.NewGuid();
            Guid sessionId = await StartAsync(owner, NextGenSoftware.OASIS.Web7.Core.Enums.RetentionMode.Permanent);

            for (int i = 0; i < SymbiosisSessionManager.MaxAuditEntries + 10; i++)
                Assert.IsFalse((await Sessions(owner).SubmitSignalsAsync(sessionId, Samples(1))).IsError);

            SymbiosisSession session = (await Sessions(owner).GetSessionAsync(sessionId)).Result;
            Assert.AreEqual(SymbiosisSessionManager.MaxAuditEntries, session.AuditLog.Count);
            Assert.AreEqual(11, session.AuditEntriesDropped);
            StringAssert.Contains(session.AuditLog.Last(), "processed 1 signal sample");
        }

        [TestMethod]
        public async Task EphemeralSession_StoresNothingDerivedFromTheSignal()
        {
            Guid owner = Guid.NewGuid();
            Guid sessionId = await StartAsync(owner);
            var holons = new HolonManager(_store, _dna);
            int versionBefore = (await holons.LoadHolonAsync(sessionId, false)).Result.Version;

            for (int i = 0; i < 3; i++)
                Assert.IsFalse((await Sessions(owner).SubmitSignalsAsync(sessionId, Samples(2))).IsError);

            Assert.IsNotNull((await Sessions(owner).GetSessionAsync(sessionId)).Result.LastIntentionState, "The live state is served from memory.");
            var stored = (await holons.LoadHolonAsync(sessionId, false)).Result;
            Assert.AreEqual(versionBefore, stored.Version, "Submitting signals must not write the session.");
            Assert.IsFalse(stored.MetaData.TryGetValue("LastIntentionState", out object held) && held != null);

            Assert.IsFalse((await Sessions(owner).EndSessionAsync(sessionId)).IsError);
            stored = (await holons.LoadHolonAsync(sessionId, false)).Result;
            Assert.IsFalse(stored.MetaData.TryGetValue("LastIntentionState", out held) && held != null);
            StringAssert.Contains(stored.MetaData["AuditLog"].ToString(), "3 signal batch(es) processed in memory, none stored.");
            Assert.IsNull((await Sessions(owner).GetSessionAsync(sessionId)).Result.LastIntentionState);
        }

        [TestMethod]
        public async Task Purge_DeletesEndedEphemeralSessionsOnlyWhenApplied()
        {
            Guid owner = Guid.NewGuid();
            Guid ended = await StartAsync(owner);
            Guid running = await StartAsync(owner);
            Guid kept = await StartAsync(owner, NextGenSoftware.OASIS.Web7.Core.Enums.RetentionMode.Permanent);
            Assert.IsFalse((await Sessions(owner).EndSessionAsync(ended)).IsError);
            Assert.IsFalse((await Sessions(owner).EndSessionAsync(kept)).IsError);

            var dryRun = await Sessions(Guid.Empty).PurgeStoredEphemeralSessionsAsync(false, DateTime.UtcNow);
            Assert.IsFalse(dryRun.IsError, dryRun.Message);
            Assert.AreEqual(3, dryRun.Result.Sessions);
            Assert.AreEqual(1, dryRun.Result.Matched);
            Assert.AreEqual(0, dryRun.Result.Deleted);
            Assert.IsFalse((await Sessions(owner).GetSessionAsync(ended)).IsError);

            var applied = await Sessions(Guid.Empty).PurgeStoredEphemeralSessionsAsync(true, DateTime.UtcNow);
            Assert.IsFalse(applied.IsError, applied.Message);
            Assert.AreEqual(1, applied.Result.Deleted);
            Assert.IsTrue((await Sessions(owner).GetSessionAsync(ended)).IsError);
            Assert.IsFalse((await Sessions(owner).GetSessionAsync(running)).IsError);
            Assert.IsFalse((await Sessions(owner).GetSessionAsync(kept)).IsError);

            var later = await Sessions(Guid.Empty).PurgeStoredEphemeralSessionsAsync(true, DateTime.UtcNow.AddHours(25));
            Assert.AreEqual(1, later.Result.Deleted, "A session abandoned while active is removed too.");
        }

        [TestMethod]
        public async Task Purge_SkipsRecordsWhoseDetailsCannotBeRead()
        {
            var holons = new HolonManager(_store, _dna);
            Guid owner = Guid.NewGuid();

            var bare = await holons.SaveHolonAsync(new Holon(HolonType.SymbiosisSession) { Name = "no metadata" }, owner, false);
            Assert.IsFalse(bare.IsError, bare.Message);

            Guid permanent = await StartAsync(owner, NextGenSoftware.OASIS.Web7.Core.Enums.RetentionMode.Permanent);
            Assert.IsFalse((await Sessions(owner).EndSessionAsync(permanent)).IsError);
            var stored = (await holons.LoadHolonAsync(permanent, false)).Result;
            Assert.IsTrue(stored.MetaData.Remove("Retention"));
            Assert.IsFalse((await holons.SaveHolonAsync(stored, owner, false)).IsError);

            var dryRun = await Sessions(Guid.Empty).PurgeStoredEphemeralSessionsAsync(false, DateTime.UtcNow);
            Assert.AreEqual(2, dryRun.Result.Skipped);
            Assert.AreEqual(0, dryRun.Result.Matched);

            var applied = await Sessions(Guid.Empty).PurgeStoredEphemeralSessionsAsync(true, DateTime.UtcNow);
            Assert.IsFalse(applied.IsError, applied.Message);
            Assert.AreEqual(2, applied.Result.Skipped);
            Assert.AreEqual(0, applied.Result.Deleted);
            Assert.IsNotNull((await holons.LoadHolonAsync(bare.Result.Id, false)).Result);
            Assert.IsNotNull((await holons.LoadHolonAsync(permanent, false)).Result);
        }

        [TestMethod]
        public async Task Purge_IsNotStoppedByADamagedAuditLog()
        {
            var holons = new HolonManager(_store, _dna);
            Guid owner = Guid.NewGuid();
            Guid damaged = await StartAsync(owner);
            Guid sound = await StartAsync(owner);
            Assert.IsFalse((await Sessions(owner).EndSessionAsync(damaged)).IsError);
            Assert.IsFalse((await Sessions(owner).EndSessionAsync(sound)).IsError);
            var stored = (await holons.LoadHolonAsync(damaged, false)).Result;
            stored.MetaData["AuditLog"] = "{not json";
            Assert.IsFalse((await holons.SaveHolonAsync(stored, owner, false)).IsError);

            var applied = await Sessions(Guid.Empty).PurgeStoredEphemeralSessionsAsync(true, DateTime.UtcNow);
            Assert.IsFalse(applied.IsError, applied.Message);
            Assert.AreEqual(2, applied.Result.Deleted);
            Assert.AreEqual(0, applied.Result.Skipped);
        }

        [TestMethod]
        public async Task Space_IsReadableByCreatorAndMembersOnly()
        {
            Guid creator = Guid.NewGuid(), member = Guid.NewGuid(), outsider = Guid.NewGuid();
            Guid spaceId = (await Spaces(creator).CreateSpaceAsync("Room")).Result.Id;

            Assert.AreEqual(CollectiveConsciousnessManager.SpaceNotFoundCode, (await Spaces(outsider).GetAggregateFieldAsync(spaceId)).ErrorCode);

            Guid memberSession = await StartAsync(member);
            Assert.IsFalse((await Sessions(member).SubmitSignalsAsync(memberSession, Samples(1))).IsError);
            Assert.IsFalse((await Spaces(member).JoinSpaceAsync(spaceId, memberSession)).IsError);

            CollectiveConsciousnessSpace memberView = (await Spaces(member).GetAggregateFieldAsync(spaceId)).Result;
            Assert.AreEqual(0, memberView.ParticipantSessionIds.Count);
            Assert.AreEqual(0, memberView.MemberAvatarIds.Count);
            Assert.AreEqual(1, memberView.ParticipantCount);
            Assert.IsNotNull(memberView.AggregateState, "The aggregate includes the member's session state.");

            CollectiveConsciousnessSpace creatorView = (await Spaces(creator).GetAggregateFieldAsync(spaceId)).Result;
            CollectionAssert.AreEqual(new[] { memberSession }, creatorView.ParticipantSessionIds);
            CollectionAssert.AreEqual(new[] { member }, creatorView.MemberAvatarIds);
        }

        [TestMethod]
        public async Task Space_CannotBeJoinedWithAnotherAvatarsSession()
        {
            Guid creator = Guid.NewGuid(), owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid spaceId = (await Spaces(creator).CreateSpaceAsync("Room")).Result.Id;
            Guid ownerSession = await StartAsync(owner);

            Assert.IsTrue((await Spaces(other).JoinSpaceAsync(spaceId, ownerSession)).IsError);
            Assert.AreEqual(CollectiveConsciousnessManager.SpaceNotFoundCode, (await Spaces(other).GetAggregateFieldAsync(spaceId)).ErrorCode);
            Assert.AreEqual(0, (await Spaces(creator).GetAggregateFieldAsync(spaceId)).Result.ParticipantCount);
        }

        [TestMethod]
        public async Task SpaceName_IsBounded()
        {
            Guid creator = Guid.NewGuid();
            Assert.IsTrue((await Spaces(creator).CreateSpaceAsync(" ")).IsError);
            Assert.IsTrue((await Spaces(creator).CreateSpaceAsync(new string('n', CollectiveConsciousnessManager.MaxNameLength + 1))).IsError);
            Assert.IsFalse((await Spaces(creator).CreateSpaceAsync(new string('n', CollectiveConsciousnessManager.MaxNameLength))).IsError);
        }

        [TestMethod]
        public async Task SpaceStoredWithoutACreator_ShowsNoParticipantIdsAndNeedsMembership()
        {
            Guid someone = Guid.NewGuid(), joiner = Guid.NewGuid();
            Guid earlierSession = await StartAsync(someone);
            Holon holon = new Holon(HolonType.CollectiveConsciousnessSpace) { Id = Guid.NewGuid(), Name = "Old room" };
            holon.MetaData["Name"] = "Old room";
            holon.MetaData["ParticipantSessionIds"] = JsonSerializer.Serialize(new List<Guid> { earlierSession });
            holon.MetaData["CreatedUtc"] = DateTime.UtcNow.ToString("o");
            Guid spaceId = (await new HolonManager(_store, _dna).SaveHolonAsync(holon, someone, false)).Result.Id;

            Assert.AreEqual(CollectiveConsciousnessManager.SpaceNotFoundCode, (await Spaces(someone).GetAggregateFieldAsync(spaceId)).ErrorCode);

            Guid joinerSession = await StartAsync(joiner);
            Assert.IsFalse((await Spaces(joiner).JoinSpaceAsync(spaceId, joinerSession)).IsError);
            CollectiveConsciousnessSpace view = (await Spaces(joiner).GetAggregateFieldAsync(spaceId)).Result;
            Assert.AreEqual(0, view.ParticipantSessionIds.Count);
            Assert.AreEqual(2, view.ParticipantCount);
        }
    }
}
