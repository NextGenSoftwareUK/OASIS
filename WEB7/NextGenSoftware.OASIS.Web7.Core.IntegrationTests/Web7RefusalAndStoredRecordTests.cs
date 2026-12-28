using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.Web7.Core.Managers;
using NextGenSoftware.OASIS.Web7.Core.Models;
using BioSignalType = NextGenSoftware.OASIS.Web7.Core.Enums.BioSignalType;
using Retention = NextGenSoftware.OASIS.Web7.Core.Enums.RetentionMode;

namespace NextGenSoftware.OASIS.Web7.Core.IntegrationTests
{
    /// <summary>Refusals, retention modes and records stored in older or damaged shapes, on a real LocalFileOASIS store. Signed: Tess (Claude).</summary>
    [TestClass]
    public sealed class Web7RefusalAndStoredRecordTests
    {
        private DirectoryInfo _folder;
        private LocalFileOASIS _store;
        private OASISDNA _dna;
        private OASISDNA _previousDna;

        [TestInitialize]
        public void Start()
        {
            _folder = Directory.CreateTempSubdirectory("oasis-web7-refusals-");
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

        private static BioSignalSample Sample() => new BioSignalSample { SignalType = BioSignalType.HRV, Channel = "chest", Values = new List<double> { 800, 850, 800 } };

        private async Task<Guid> StoreSessionAsync(Guid owner, bool consent, Retention retention, double? focus = null, int auditEntries = 0, long dropped = 0)
        {
            Holon holon = new Holon(HolonType.SymbiosisSession) { Id = Guid.NewGuid(), Name = "stored session" };
            holon.MetaData["AvatarId"] = owner.ToString();
            holon.MetaData["ConsentGranted"] = consent;
            holon.MetaData["IsActive"] = true;
            holon.MetaData["Retention"] = retention.ToString();
            holon.MetaData["StartedUtc"] = DateTime.UtcNow.ToString("o");
            holon.MetaData["AuditLog"] = JsonSerializer.Serialize(Enumerable.Range(0, auditEntries).Select(i => "entry " + i).ToList());
            holon.MetaData["AuditEntriesDropped"] = dropped;
            if (focus.HasValue)
                holon.MetaData["LastIntentionState"] = JsonSerializer.Serialize(new IntentionState { Focus = focus.Value, Arousal = focus.Value / 2 });

            var saved = await new HolonManager(_store, _dna).SaveHolonAsync(holon, owner, false);
            Assert.IsFalse(saved.IsError, saved.Message);
            return saved.Result.Id;
        }

        [TestMethod]
        public async Task Start_NeedsConsent()
        {
            var refused = await Sessions(Guid.NewGuid()).StartSessionAsync(false);
            Assert.IsTrue(refused.IsError);
            StringAssert.Contains(refused.Message, "Consent is required");
        }

        [TestMethod]
        public async Task Signals_RefuseMissingEmptyInfiniteAndInvasiveInput()
        {
            Guid owner = Guid.NewGuid();
            Guid session = (await Sessions(owner).StartSessionAsync(true)).Result.Id;

            var invasive = Sample();
            invasive.Channel = "Neural-Lace 1";
            var infinite = Sample();
            infinite.Values[0] = double.PositiveInfinity;
            var empty = Sample();
            empty.Values = new List<double>();
            var noValues = Sample();
            noValues.Values = null;

            foreach (List<BioSignalSample> batch in new[] { null, new List<BioSignalSample>(), new List<BioSignalSample> { null },
                new List<BioSignalSample> { empty }, new List<BioSignalSample> { noValues }, new List<BioSignalSample> { infinite }, new List<BioSignalSample> { invasive } })
                Assert.IsTrue((await Sessions(owner).SubmitSignalsAsync(session, batch)).IsError);

            StringAssert.Contains((await Sessions(owner).SubmitSignalsAsync(session, new List<BioSignalSample> { invasive })).Message, "Borg-Free");

            var noChannel = Sample();
            noChannel.Channel = null;
            Assert.IsFalse((await Sessions(owner).SubmitSignalsAsync(session, new List<BioSignalSample> { noChannel })).IsError);
        }

        [TestMethod]
        public async Task Signals_RefuseHrvIntervalsAndMagnitudesThatWouldOverflowTheMetrics()
        {
            Guid owner = Guid.NewGuid();
            Guid session = (await Sessions(owner).StartSessionAsync(true)).Result.Id;

            foreach (double interval in new[] { 0, -800, double.Epsilon, SymbiosisSessionManager.MaxRrIntervalMs + 1 })
            {
                var sample = Sample();
                sample.Values = new List<double> { interval, interval };
                var refused = await Sessions(owner).SubmitSignalsAsync(session, new List<BioSignalSample> { sample });
                Assert.IsTrue(refused.IsError, interval.ToString());
                StringAssert.Contains(refused.Message, "RR intervals");
            }

            var huge = Sample();
            huge.SignalType = BioSignalType.GSR;
            huge.Values = new List<double> { 1e200, -1e200 };
            Assert.IsTrue((await Sessions(owner).SubmitSignalsAsync(session, new List<BioSignalSample> { huge })).IsError);
        }

        [TestMethod]
        public async Task Signals_AreRefusedAfterTheSessionEndsAndWithoutStoredConsent()
        {
            Guid owner = Guid.NewGuid();
            Guid ended = (await Sessions(owner).StartSessionAsync(true)).Result.Id;
            Assert.IsFalse((await Sessions(owner).EndSessionAsync(ended)).IsError);
            Guid noConsent = await StoreSessionAsync(owner, false, Retention.Permanent);

            foreach (Guid id in new[] { ended, noConsent })
            {
                var refused = await Sessions(owner).SubmitSignalsAsync(id, new List<BioSignalSample> { Sample() });
                Assert.IsTrue(refused.IsError);
                StringAssert.Contains(refused.Message, "not active or consent");
            }

            Guid space = (await Spaces(owner).CreateSpaceAsync("Room")).Result.Id;
            Assert.IsTrue((await Spaces(owner).JoinSpaceAsync(space, noConsent)).IsError);
        }

        [TestMethod]
        public async Task SessionScopedSession_KeepsItsStateAfterEnding()
        {
            Guid owner = Guid.NewGuid();
            Guid session = (await Sessions(owner).StartSessionAsync(true, Retention.SessionScoped)).Result.Id;
            Assert.IsFalse((await Sessions(owner).SubmitSignalsAsync(session, new List<BioSignalSample> { Sample() })).IsError);
            Assert.IsFalse((await Sessions(owner).EndSessionAsync(session)).IsError);

            SymbiosisSession ended = (await Sessions(owner).GetSessionAsync(session)).Result;
            Assert.IsFalse(ended.IsActive);
            Assert.IsNotNull(ended.EndedUtc);
            Assert.IsNotNull(ended.LastIntentionState);
        }

        [TestMethod]
        public async Task StoredSession_IsTrimmedAndAnEphemeralStoredStateIsNeverReturned()
        {
            Guid owner = Guid.NewGuid();
            Guid longLog = await StoreSessionAsync(owner, true, Retention.Ephemeral, focus: 0.9, auditEntries: 150, dropped: 5);

            SymbiosisSession session = (await Sessions(owner).GetSessionAsync(longLog)).Result;

            Assert.IsNull(session.LastIntentionState);
            Assert.AreEqual(SymbiosisSessionManager.MaxAuditEntries, session.AuditLog.Count);
            Assert.AreEqual("entry 50", session.AuditLog[0]);
            Assert.AreEqual(55, session.AuditEntriesDropped);
        }

        [TestMethod]
        public async Task SessionLookups_OfAnEmptyMissingOrNonSessionIdAreNotFound()
        {
            Guid owner = Guid.NewGuid();
            Guid space = (await Spaces(owner).CreateSpaceAsync("Room")).Result.Id;

            foreach (Guid id in new[] { Guid.Empty, Guid.NewGuid(), space })
                Assert.AreEqual(SymbiosisSessionManager.SessionNotFoundCode, (await Sessions(owner).GetSessionAsync(id)).ErrorCode, id.ToString());
        }

        [TestMethod]
        public async Task Space_AveragesItsParticipantsAndCountsARepeatJoinOnce()
        {
            Guid creator = Guid.NewGuid(), member = Guid.NewGuid();
            var created = await Spaces(creator).CreateSpaceAsync("  Room  ");
            Assert.AreEqual("Room", created.Result.Name);
            Guid first = await StoreSessionAsync(creator, true, Retention.Permanent, focus: 0.2);
            Guid second = await StoreSessionAsync(member, true, Retention.Permanent, focus: 0.6);

            Assert.IsFalse((await Spaces(creator).JoinSpaceAsync(created.Result.Id, first)).IsError);
            Assert.IsFalse((await Spaces(member).JoinSpaceAsync(created.Result.Id, second)).IsError);
            Assert.IsFalse((await Spaces(member).JoinSpaceAsync(created.Result.Id, second)).IsError);

            CollectiveConsciousnessSpace view = (await Spaces(creator).GetAggregateFieldAsync(created.Result.Id)).Result;
            Assert.AreEqual(2, view.ParticipantCount);
            Assert.AreEqual(2, view.MemberAvatarIds.Count);
            Assert.AreEqual(0.4, view.AggregateState.Focus, 1e-9);
            Assert.AreEqual(0.2, view.AggregateState.Arousal, 1e-9);
        }

        [TestMethod]
        public async Task Space_UnknownOrNonSpaceIdsAreNotFound()
        {
            Guid owner = Guid.NewGuid();
            Guid session = (await Sessions(owner).StartSessionAsync(true)).Result.Id;

            foreach (Guid id in new[] { Guid.Empty, Guid.NewGuid(), session })
            {
                Assert.AreEqual(CollectiveConsciousnessManager.SpaceNotFoundCode, (await Spaces(owner).JoinSpaceAsync(id, session)).ErrorCode);
                Assert.AreEqual(CollectiveConsciousnessManager.SpaceNotFoundCode, (await Spaces(owner).GetAggregateFieldAsync(id)).ErrorCode);
            }
        }

        [TestMethod]
        public async Task FullSpace_RefusesOneMoreSession()
        {
            Guid owner = Guid.NewGuid();
            Holon holon = new Holon(HolonType.CollectiveConsciousnessSpace) { Id = Guid.NewGuid(), Name = "Full" };
            holon.MetaData["Name"] = "Full";
            holon.MetaData["CreatorAvatarId"] = owner.ToString();
            holon.MetaData["ParticipantSessionIds"] = JsonSerializer.Serialize(Enumerable.Range(0, CollectiveConsciousnessManager.MaxParticipants).Select(_ => Guid.NewGuid()).ToList());
            Guid space = (await new HolonManager(_store, _dna).SaveHolonAsync(holon, owner, false)).Result.Id;
            Guid session = (await Sessions(owner).StartSessionAsync(true)).Result.Id;

            var refused = await Spaces(owner).JoinSpaceAsync(space, session);

            Assert.IsTrue(refused.IsError);
            StringAssert.Contains(refused.Message, "most participants");
        }
    }
}
