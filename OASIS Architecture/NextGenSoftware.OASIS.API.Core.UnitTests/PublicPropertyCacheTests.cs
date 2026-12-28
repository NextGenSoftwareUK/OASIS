using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    public class PublicPropertyCacheTests
    {
        [Fact]
        public void PropertiesAreReflectedOncePerType()
        {
            var first = PublicPropertyCache.Of(typeof(Holon));

            Assert.Same(first, PublicPropertyCache.Of(typeof(Holon)));
            Assert.Equal(typeof(Holon).GetProperties().Select(property => property.Name).OrderBy(name => name),
                first.Select(property => property.Name).OrderBy(name => name));
        }

        [Fact]
        public void NavigationsAreExactlyTheWritableHolonProperties()
        {
            var navigations = PublicPropertyCache.HolonNavigations(typeof(Holon));

            Assert.Same(navigations, PublicPropertyCache.HolonNavigations(typeof(Holon)));
            Assert.True(navigations.Any(property => property.Name == nameof(Holon.ParentHolon)));
            Assert.True(navigations.All(property => property.CanWrite && typeof(IHolonBase).IsAssignableFrom(property.PropertyType)));
            Assert.False(navigations.Any(property => property.Name == nameof(Holon.Name)));
        }
    }
}
