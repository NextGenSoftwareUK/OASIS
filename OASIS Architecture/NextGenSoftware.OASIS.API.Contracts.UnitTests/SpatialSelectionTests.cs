using System;
using NextGenSoftware.OASIS.API.Contracts.Interfaces;
using NextGenSoftware.OASIS.API.Contracts.Spatial;
using Xunit;

namespace NextGenSoftware.OASIS.API.Contracts.UnitTests
{
    public class SpatialSelectionTests
    {
        sealed class Adapter : IOASISSpatialProvider
        {
            public string Id => MissingId ? throw new EntryPointNotFoundException() : Name;
            public string Name = "local";
            public bool MissingId;
            public bool MissingDepth;
            public SpatialMode Mode { get; set; }
            public bool Available { get; set; } = true;
            public SpatialFeature Capabilities(bool online)
            {
                if (MissingDepth) throw new DllNotFoundException();
                return SpatialFeature.Tracking | (online ? SpatialFeature.Localization : SpatialFeature.None);
            }
        }

        [Fact]
        public void MissingModulesAndBrokenPreferenceLeaveLocalTrackingAvailable()
        {
            var registry = new SpatialRegistry<int> { PreferredId = "optional" };
            registry.Register(_ => throw new DllNotFoundException());
            registry.Register(_ => new Adapter { MissingDepth = true });
            registry.Register(_ => new Adapter { MissingId = true });
            var local = new Adapter();
            Assert.Same(local, registry.Resolve(0, local, SpatialFeature.Tracking, false));
        }

        [Fact]
        public void PreferenceCannotOverrideConnectivityOrMode()
        {
            var local = new Adapter();
            var remote = new Adapter { Name = "network" };
            var headset = new Adapter { Mode = SpatialMode.Virtual };
            var registry = new SpatialRegistry<int> { PreferredId = "NETWORK" };
            registry.Register(_ => local);
            registry.Register(_ => remote);
            registry.Register(_ => headset);
            Assert.Same(remote, registry.Resolve(0, local, SpatialFeature.Localization, true));
            Assert.Null(registry.Resolve(0, local, SpatialFeature.Localization, false));
            Assert.Same(headset, registry.Resolve(0, local, SpatialFeature.Tracking, false, SpatialMode.Virtual));
            remote.Available = false;
            Assert.Same(local, registry.Resolve(0, local, SpatialFeature.Tracking, true));
            Assert.Null(registry.Resolve(0, local, SpatialFeature.Depth, true));
        }

        [Fact]
        public void UnexpectedAdapterErrorsRemainVisible()
        {
            var registry = new SpatialRegistry<int>();
            registry.Register(_ => throw new FormatException());
            Assert.Throws<FormatException>(() => registry.Resolve(0, new Adapter(), SpatialFeature.Tracking, false));
        }
    }
}
