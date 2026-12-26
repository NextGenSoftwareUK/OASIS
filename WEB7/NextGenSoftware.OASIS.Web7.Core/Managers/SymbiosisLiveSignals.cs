using System;
using System.Collections.Concurrent;
using System.Linq;
using NextGenSoftware.OASIS.Web7.Core.Models;

namespace NextGenSoftware.OASIS.Web7.Core.Managers
{
    /// <summary>
    /// The latest signal-derived state of Ephemeral sessions. It lives only in this process and is never stored, so an
    /// ended session leaves nothing behind. It is dropped when the session ends, after <see cref="IdleLifetime"/> without
    /// a signal, or when the process restarts; each instance of the service holds its own.
    /// </summary>
    internal static class SymbiosisLiveSignals
    {
        public static readonly TimeSpan IdleLifetime = TimeSpan.FromHours(1);
        private const int SweepAt = 1000;

        internal sealed record Live(IntentionState State, long Batches, DateTime LastSignalUtc);

        private static readonly ConcurrentDictionary<Guid, Live> Sessions = new ConcurrentDictionary<Guid, Live>();

        public static void Record(Guid sessionId, IntentionState state)
        {
            DateTime now = DateTime.UtcNow;

            if (Sessions.Count >= SweepAt)
            {
                foreach (var idle in Sessions.Where(s => now - s.Value.LastSignalUtc > IdleLifetime).ToList())
                    Sessions.TryRemove(idle.Key, out _);
            }

            Sessions.AddOrUpdate(sessionId, new Live(state, 1, now), (_, live) => new Live(state, live.Batches + 1, now));
        }

        public static Live Get(Guid sessionId) =>
            Sessions.TryGetValue(sessionId, out Live live) && DateTime.UtcNow - live.LastSignalUtc <= IdleLifetime ? live : null;

        public static Live Remove(Guid sessionId) => Sessions.TryRemove(sessionId, out Live live) ? live : null;
    }
}
