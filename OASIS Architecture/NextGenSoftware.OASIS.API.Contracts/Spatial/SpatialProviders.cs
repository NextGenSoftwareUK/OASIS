using System;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.Contracts.Spatial
{
    // Factories borrow the current loader. A null result means the loader is incompatible.
    public sealed class SpatialRegistry<TLoader>
    {
        readonly List<Func<TLoader, IOASISSpatialProvider>> factories = new List<Func<TLoader, IOASISSpatialProvider>>();
        public string PreferredId { get; set; }

        public void Register(Func<TLoader, IOASISSpatialProvider> factory)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            if (!factories.Contains(factory)) factories.Add(factory);
        }

        public bool Unregister(Func<TLoader, IOASISSpatialProvider> factory) => factories.Remove(factory);

        public IOASISSpatialProvider Resolve(TLoader loader, IOASISSpatialProvider fallback, SpatialFeature required, bool online, SpatialMode mode = SpatialMode.Augmented)
        {
            return SpatialProviders.Select(Candidates(loader, fallback), mode,
                required, online, PreferredId);
        }

        IEnumerable<IOASISSpatialProvider> Candidates(TLoader loader, IOASISSpatialProvider fallback)
        {
            foreach (var factory in factories)
            {
                IOASISSpatialProvider adapter;
                try { adapter = factory(loader); }
                catch (Exception error) when (SpatialProviders.ProbeUnavailable(error)) { continue; }
                yield return adapter;
            }
            yield return fallback;
        }
    }

    public static class SpatialProviders
    {
        // Optional native modules may be absent or their session may be shutting down.
        internal static bool ProbeUnavailable(Exception error) =>
            error is NotSupportedException || error is InvalidOperationException ||
            error is DllNotFoundException || error is EntryPointNotFoundException;

        public static bool Supports(IOASISSpatialProvider provider, SpatialMode mode,
            SpatialFeature required, bool online)
        {
            try
            {
                return provider != null && provider.Mode == mode && provider.Available &&
                    (provider.Capabilities(online) & required) == required;
            }
            catch (Exception error) when (ProbeUnavailable(error)) { return false; }
        }

        // Keep registration order as fallback. A preference cannot override required features.
        public static T Select<T>(IEnumerable<T> providers, SpatialMode mode, SpatialFeature required,
            bool online, string preferred = null) where T : class, IOASISSpatialProvider
        {
            T fallback = null;
            foreach (var candidate in providers)
            {
                if (!Supports(candidate, mode, required, online)) continue;
                if (string.IsNullOrEmpty(preferred)) return candidate;
                try
                {
                    if (string.Equals(candidate.Id, preferred, StringComparison.OrdinalIgnoreCase))
                        return candidate;
                }
                catch (Exception error) when (ProbeUnavailable(error)) { continue; }
                if (fallback == null) fallback = candidate;
            }
            return fallback;
        }
    }
}
