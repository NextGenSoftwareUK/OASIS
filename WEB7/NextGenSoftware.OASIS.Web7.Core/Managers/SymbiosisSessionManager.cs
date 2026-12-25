using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.Core.Managers
{
    /// <summary>
    /// Manages the lifecycle of WEB7 symbiosis sessions. Enforces the Borg-Free pledge as code, not just policy:
    /// no signal is ever processed without explicit consent, every session can be ended instantly by the human
    /// with zero residue (the default retention mode is Ephemeral), and channel names are screened against
    /// invasive/implant terminology as a defence-in-depth check on top of the BioSignalType enum already only
    /// containing non-invasive, externally-read modalities.
    /// </summary>
    public class SymbiosisSessionManager : OASISManager
    {
        /// <summary>The most samples one SubmitSignals call may carry.</summary>
        public const int MaxSamplesPerBatch = 32;
        /// <summary>The most values one sample may carry (32 seconds at 256 Hz).</summary>
        public const int MaxValuesPerSample = 8192;
        /// <summary>The shortest RR interval accepted in an HRV sample, in milliseconds.</summary>
        public const double MinRrIntervalMs = 1;
        /// <summary>The longest RR interval accepted in an HRV sample, in milliseconds.</summary>
        public const double MaxRrIntervalMs = 60000;
        /// <summary>The largest magnitude of any sample value; larger ones overflow the squared sums the metrics are built from.</summary>
        public const double MaxValueMagnitude = 1e12;
        /// <summary>The longest channel name accepted.</summary>
        public const int MaxChannelLength = 64;
        /// <summary>The newest audit entries a session keeps; older ones are dropped and counted in <see cref="SymbiosisSession.AuditEntriesDropped"/>.</summary>
        public const int MaxAuditEntries = 100;

        /// <summary>An Ephemeral session still marked active this long after it started is treated as abandoned by the purge.</summary>
        public static readonly TimeSpan AbandonedAfter = TimeSpan.FromHours(24);

        /// <summary>The one reply for a session that does not exist, is not a session, or belongs to another avatar.</summary>
        public const string SessionNotFoundCode = "SESSION_NOT_FOUND";

        private static readonly string[] InvasiveChannelTerms = { "implant", "subdermal", "cranial", "neural-lace", "electrode-array-internal" };

        private readonly IntentionEngine _intentionEngine = new IntentionEngine();

        public SymbiosisSessionManager(Guid avatarId, OASISDNA OASISDNA = null) : base(avatarId, OASISDNA) { }

        public SymbiosisSessionManager(IOASISStorageProvider OASISStorageProvider, Guid avatarId, OASISDNA OASISDNA = null)
            : base(OASISStorageProvider, avatarId, OASISDNA) { }

        /// <summary>
        /// Starts a new symbiosis session owned by this manager's avatar (the signed-in caller). ConsentGranted must be
        /// explicitly true - the default is always private/disconnected.
        /// </summary>
        public async Task<OASISResult<SymbiosisSession>> StartSessionAsync(bool consentGranted, Enums.RetentionMode retention = Enums.RetentionMode.Ephemeral)
        {
            OASISResult<SymbiosisSession> result = new OASISResult<SymbiosisSession>();

            if (AvatarId == Guid.Empty)
            {
                OASISErrorHandling.HandleError(ref result, "A signed-in avatar is required to start a WEB7 symbiosis session.");
                return result;
            }

            if (!consentGranted)
            {
                OASISErrorHandling.HandleError(ref result, "Consent is required to start a WEB7 symbiosis session. The connection is always voluntary - nothing connects without explicit human consent.");
                return result;
            }

            SymbiosisSession session = new SymbiosisSession { Id = Guid.NewGuid(), AvatarId = AvatarId, ConsentGranted = true, Retention = retention };
            AddAudit(session, "session started with explicit consent.");

            Holon holon = new Holon(HolonType.SymbiosisSession) { Name = $"Symbiosis-{session.Id}", Description = "WEB7 symbiosis session." };
            WriteSessionToMetaData(holon, session);

            OASISResult<IHolon> saveResult = await Data.SaveHolonAsync(holon, AvatarId, false);

            if (saveResult.IsError || saveResult.Result == null)
            {
                OASISErrorHandling.HandleError($"WEB7 symbiosis session save failed: {saveResult.Message}");
                OASISErrorHandling.HandleError(ref result, "The symbiosis session could not be saved.");
                return result;
            }

            session.Id = saveResult.Result.Id;
            result.Result = session;
            return result;
        }

        /// <summary>Submits a batch of raw bio-signal samples for an active, consenting session and returns the freshly computed intention state.</summary>
        public async Task<OASISResult<IntentionState>> SubmitSignalsAsync(Guid sessionId, List<BioSignalSample> samples)
        {
            OASISResult<IntentionState> result = new OASISResult<IntentionState>();

            string complianceError = ValidateBorgFreeCompliance(samples);
            if (complianceError != null)
            {
                OASISErrorHandling.HandleError(ref result, complianceError);
                return result;
            }

            OASISResult<(IHolon Holon, SymbiosisSession Session)> owned = await LoadOwnedSessionAsync(sessionId);

            if (owned.IsError)
            {
                CopyError(owned, result);
                return result;
            }

            SymbiosisSession session = owned.Result.Session;

            if (!session.ConsentGranted || !session.IsActive)
            {
                OASISErrorHandling.HandleError(ref result, "Session is not active or consent has been withdrawn - no signal can be processed.");
                return result;
            }

            IntentionState state = _intentionEngine.ComputeIntentionState(samples);

            // Ephemeral (the default): nothing derived from the signal is stored, not even for a moment, because a storage
            // provider may keep every saved version of a record.
            if (session.Retention == Enums.RetentionMode.Ephemeral)
            {
                SymbiosisLiveSignals.Record(sessionId, state);
                result.Result = state;
                return result;
            }

            session.LastIntentionState = state;
            AddAudit(session, $"processed {samples.Count} signal sample(s).");

            if (!await SaveSessionAsync(owned.Result.Holon, session))
            {
                OASISErrorHandling.HandleError(ref result, "The symbiosis session could not be saved.");
                return result;
            }

            result.Result = state;
            return result;
        }

        /// <summary>Ends a session instantly - if retention is Ephemeral, signal-derived data is wiped immediately, leaving no trace.</summary>
        public async Task<OASISResult<bool>> EndSessionAsync(Guid sessionId)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            OASISResult<(IHolon Holon, SymbiosisSession Session)> owned = await LoadOwnedSessionAsync(sessionId);

            if (owned.IsError)
            {
                CopyError(owned, result);
                return result;
            }

            SymbiosisSession session = owned.Result.Session;
            session.IsActive = false;
            session.EndedUtc = DateTime.UtcNow;
            AddAudit(session, "session ended by human. Reversible by design - no trace left behind.");

            if (session.Retention == Enums.RetentionMode.Ephemeral)
            {
                session.LastIntentionState = null;
                long batches = SymbiosisLiveSignals.Remove(sessionId)?.Batches ?? 0;
                AddAudit(session, $"ephemeral retention: {batches} signal batch(es) processed in memory, none stored.");
            }

            if (!await SaveSessionAsync(owned.Result.Holon, session))
            {
                OASISErrorHandling.HandleError(ref result, "The symbiosis session could not be saved.");
                return result;
            }

            result.Result = true;
            return result;
        }

        /// <summary>
        /// Removes what was stored before Ephemeral sessions stopped storing signal-derived data: it permanently deletes
        /// every Ephemeral session record, with its saved versions, that has ended or started more than
        /// <see cref="AbandonedAfter"/> before <paramref name="nowUtc"/>. With <paramref name="apply"/> false it only counts.
        /// An operator task across all avatars; no API calls it.
        /// </summary>
        public async Task<OASISResult<SessionPurgeReport>> PurgeStoredEphemeralSessionsAsync(bool apply, DateTime nowUtc)
        {
            var result = new OASISResult<SessionPurgeReport>();
            var all = await Data.LoadAllHolonsAsync(HolonType.SymbiosisSession, loadChildren: false, systemRead: true);

            if (all.IsError || all.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, $"The symbiosis sessions could not be listed: {all.Message}");
                return result;
            }

            var report = new SessionPurgeReport();
            result.Result = report;

            foreach (IHolon holon in all.Result.Where(h => h.HolonType == HolonType.SymbiosisSession).ToList())
            {
                report.Sessions++;

                // A record whose own details cannot be read is never deleted: it may be a Permanent session.
                if (!TryReadPurgeFields(holon, out Guid owner, out Enums.RetentionMode retention, out bool isActive, out DateTime startedUtc))
                {
                    report.Skipped++;
                    continue;
                }

                if (retention != Enums.RetentionMode.Ephemeral
                    || (isActive && nowUtc - startedUtc <= AbandonedAfter))
                    continue;

                report.Matched++;

                if (!apply)
                    continue;

                var deleted = await Data.DeleteHolonAsync(holon.Id, owner, softDelete: false);

                if (deleted.IsError)
                {
                    report.Failed++;
                    OASISErrorHandling.HandleError(ref result, $"Session {holon.Id} was not deleted: {deleted.Message}");
                }
                else
                    report.Deleted++;
            }

            return result;
        }

        /// <summary>Returns a session of this manager's avatar. Another avatar's session, a missing one and a record that is not a session all get the same not-found error.</summary>
        public async Task<OASISResult<SymbiosisSession>> GetSessionAsync(Guid sessionId)
        {
            OASISResult<SymbiosisSession> result = new OASISResult<SymbiosisSession>();
            OASISResult<(IHolon Holon, SymbiosisSession Session)> owned = await LoadOwnedSessionAsync(sessionId);

            if (owned.IsError)
                CopyError(owned, result);
            else
                result.Result = owned.Result.Session;

            return result;
        }

        /// <summary>
        /// Loads a stored session whatever its owner, for the collective-space aggregate, which only reads the last intention
        /// state. Not for anything returned to a caller as a session.
        /// </summary>
        internal async Task<OASISResult<SymbiosisSession>> LoadStoredSessionAsync(Guid sessionId)
        {
            OASISResult<SymbiosisSession> result = new OASISResult<SymbiosisSession>();
            OASISResult<IHolon> stored = await LoadSessionHolonAsync(sessionId);

            if (stored.IsError)
                CopyError(stored, result);
            else
                result.Result = ReadCurrentSession(stored.Result);

            return result;
        }

        private async Task<OASISResult<(IHolon Holon, SymbiosisSession Session)>> LoadOwnedSessionAsync(Guid sessionId)
        {
            var result = new OASISResult<(IHolon Holon, SymbiosisSession Session)>();

            if (AvatarId == Guid.Empty)
            {
                NotFound(result);
                return result;
            }

            OASISResult<IHolon> stored = await LoadSessionHolonAsync(sessionId);

            if (stored.IsError)
            {
                CopyError(stored, result);
                return result;
            }

            SymbiosisSession session = ReadCurrentSession(stored.Result);

            if (session.AvatarId == Guid.Empty || session.AvatarId != AvatarId)
            {
                NotFound(result);
                return result;
            }

            result.Result = (stored.Result, session);
            return result;
        }

        private async Task<OASISResult<IHolon>> LoadSessionHolonAsync(Guid sessionId)
        {
            var result = new OASISResult<IHolon>();
            OASISResult<IHolon> loadResult = sessionId == Guid.Empty ? null : await Data.LoadHolonAsync(sessionId, false);

            if (loadResult == null || loadResult.IsError || loadResult.Result == null
                || loadResult.Result.Id != sessionId || loadResult.Result.HolonType != HolonType.SymbiosisSession)
            {
                NotFound(result);
                return result;
            }

            result.Result = loadResult.Result;
            return result;
        }

        // An Ephemeral session's state comes from memory only: a value stored before this rule is never returned, and the
        // next save clears it.
        private static SymbiosisSession ReadCurrentSession(IHolon holon)
        {
            SymbiosisSession session = ReadSessionFromMetaData(holon);

            if (session.Retention == Enums.RetentionMode.Ephemeral)
                session.LastIntentionState = session.IsActive ? SymbiosisLiveSignals.Get(session.Id)?.State : null;

            return session;
        }

        private static void NotFound<T>(OASISResult<T> result)
        {
            OASISErrorHandling.HandleError(ref result, "Session not found.");
            result.ErrorCode = SessionNotFoundCode;
        }

        private static void CopyError<TFrom, TTo>(OASISResult<TFrom> from, OASISResult<TTo> to)
        {
            OASISErrorHandling.HandleError(ref to, from.Message);
            to.ErrorCode = from.ErrorCode;
        }

        private static void AddAudit(SymbiosisSession session, string entry)
        {
            session.AuditLog.Add($"{DateTime.UtcNow:o} - {entry}");
            int excess = session.AuditLog.Count - MaxAuditEntries;

            if (excess > 0)
            {
                session.AuditLog.RemoveRange(0, excess);
                session.AuditEntriesDropped += excess;
            }
        }

        /// <summary>
        /// Defence-in-depth Borg-Free check: BioSignalType already only contains non-invasive modalities at the type
        /// level, so this also screens free-text channel names against invasive/implant terminology in case a future
        /// signal type or device profile is added without due care.
        /// </summary>
        private static string ValidateBorgFreeCompliance(List<BioSignalSample> samples)
        {
            if (samples == null || samples.Count == 0)
                return "At least one bio-signal sample is required.";

            if (samples.Count > MaxSamplesPerBatch)
                return $"At most {MaxSamplesPerBatch} bio-signal samples may be sent at once.";

            foreach (BioSignalSample sample in samples)
            {
                if (sample == null || sample.Values == null || sample.Values.Count == 0)
                    return "Every bio-signal sample needs at least one value.";

                if (sample.Values.Count > MaxValuesPerSample)
                    return $"A bio-signal sample may carry at most {MaxValuesPerSample} values.";

                if (sample.Values.Any(v => double.IsNaN(v) || double.IsInfinity(v)))
                    return "Bio-signal values must be finite numbers.";

                // HRV values are times between heartbeats, so zero or less is meaningless (and makes the heart rate infinite).
                if (sample.SignalType == Enums.BioSignalType.HRV && sample.Values.Any(v => v < MinRrIntervalMs || v > MaxRrIntervalMs))
                    return $"HRV RR intervals must be greater than 0: between {MinRrIntervalMs} and {MaxRrIntervalMs} ms.";

                if (sample.Values.Any(v => Math.Abs(v) > MaxValueMagnitude))
                    return $"Bio-signal values may be at most {MaxValueMagnitude} in magnitude.";

                if (string.IsNullOrEmpty(sample.Channel))
                    continue;

                if (sample.Channel.Length > MaxChannelLength)
                    return $"A channel name may be at most {MaxChannelLength} characters.";

                string channelLower = sample.Channel.ToLowerInvariant();

                if (InvasiveChannelTerms.Any(term => channelLower.Contains(term)))
                    return $"Rejected: channel '{sample.Channel}' implies an invasive/implanted signal source. WEB7 is Borg-Free by architecture - only externally-read, non-invasive signals are accepted.";
            }

            return null;
        }

        private async Task<bool> SaveSessionAsync(IHolon holon, SymbiosisSession session)
        {
            WriteSessionToMetaData(holon, session);
            OASISResult<IHolon> saveResult = await Data.SaveHolonAsync(holon, AvatarId, false);

            if (saveResult.IsError)
                OASISErrorHandling.HandleError($"WEB7 symbiosis session save failed: {saveResult.Message}");

            return !saveResult.IsError;
        }

        private static void WriteSessionToMetaData(IHolon holon, SymbiosisSession session)
        {
            holon.MetaData["AvatarId"] = session.AvatarId.ToString();
            holon.MetaData["ConsentGranted"] = session.ConsentGranted;
            holon.MetaData["IsActive"] = session.IsActive;
            holon.MetaData["Retention"] = session.Retention.ToString();
            holon.MetaData["StartedUtc"] = session.StartedUtc.ToString("o");
            holon.MetaData["EndedUtc"] = session.EndedUtc?.ToString("o");
            holon.MetaData["LastIntentionState"] = session.LastIntentionState != null ? JsonSerializer.Serialize(session.LastIntentionState) : null;
            holon.MetaData["AuditLog"] = JsonSerializer.Serialize(session.AuditLog);
            holon.MetaData["AuditEntriesDropped"] = session.AuditEntriesDropped;
        }

        /// <summary>
        /// Reads only what the purge decides on, with no defaults. False when any of it is missing or unreadable. It does
        /// not parse the audit log or intention state, so a damaged one cannot stop the purge.
        /// </summary>
        private static bool TryReadPurgeFields(IHolon holon, out Guid avatarId, out Enums.RetentionMode retention, out bool isActive, out DateTime startedUtc)
        {
            avatarId = Guid.Empty;
            retention = default;
            isActive = false;
            startedUtc = default;

            string Text(string key) => holon.MetaData != null && holon.MetaData.TryGetValue(key, out object value) ? value?.ToString() : null;

            return Guid.TryParse(Text("AvatarId"), out avatarId)
                && Enum.TryParse(Text("Retention"), true, out retention) && Enum.IsDefined(typeof(Enums.RetentionMode), retention)
                && bool.TryParse(Text("IsActive"), out isActive)
                && DateTime.TryParse(Text("StartedUtc"), null, System.Globalization.DateTimeStyles.RoundtripKind, out startedUtc);
        }

        private static SymbiosisSession ReadSessionFromMetaData(IHolon holon)
        {
            SymbiosisSession session = new SymbiosisSession
            {
                Id = holon.Id,
                AvatarId = holon.MetaData.TryGetValue("AvatarId", out object a) && Guid.TryParse(a?.ToString(), out Guid aid) ? aid : Guid.Empty,
                ConsentGranted = holon.MetaData.TryGetValue("ConsentGranted", out object c) && c != null && Convert.ToBoolean(c),
                IsActive = holon.MetaData.TryGetValue("IsActive", out object i) && i != null && Convert.ToBoolean(i),
                StartedUtc = holon.MetaData.TryGetValue("StartedUtc", out object s) && s != null && DateTime.TryParse(s.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime st) ? st : DateTime.UtcNow
            };

            if (holon.MetaData.TryGetValue("Retention", out object r) && Enum.TryParse(r?.ToString(), true, out Enums.RetentionMode retention))
                session.Retention = retention;

            if (holon.MetaData.TryGetValue("EndedUtc", out object e) && e != null && DateTime.TryParse(e.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime ed))
                session.EndedUtc = ed;

            if (holon.MetaData.TryGetValue("LastIntentionState", out object lis) && lis != null)
                session.LastIntentionState = JsonSerializer.Deserialize<IntentionState>(lis.ToString());

            if (holon.MetaData.TryGetValue("AuditLog", out object log) && log != null)
                session.AuditLog = JsonSerializer.Deserialize<List<string>>(log.ToString()) ?? new List<string>();

            if (holon.MetaData.TryGetValue("AuditEntriesDropped", out object dropped) && dropped != null && long.TryParse(dropped.ToString(), out long droppedCount))
                session.AuditEntriesDropped = droppedCount;

            // A session stored before the audit cap existed is trimmed the next time it is saved.
            int excess = session.AuditLog.Count - MaxAuditEntries;
            if (excess > 0)
            {
                session.AuditLog.RemoveRange(0, excess);
                session.AuditEntriesDropped += excess;
            }

            return session;
        }
    }
}
