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
                yield return factory(loader);
            yield return fallback;
        }
    }

    public static class SpatialProviders
    {
        // Keep registration order as fallback. A preference cannot override required features.
        public static T Select<T>(IEnumerable<T> providers, SpatialMode mode, SpatialFeature required,
            bool online, string preferred = null) where T : class, IOASISSpatialProvider
        {
            T fallback = null;
            foreach (var candidate in providers)
            {
                if (candidate == null || candidate.Mode != mode || !candidate.Available) continue;
                if ((candidate.Capabilities(online) & required) != required) continue;
                if (string.IsNullOrEmpty(preferred) ||
                    string.Equals(candidate.Id, preferred, StringComparison.OrdinalIgnoreCase))
                    return candidate;
                if (fallback == null) fallback = candidate;
            }
            return fallback;
        }
    }
}
