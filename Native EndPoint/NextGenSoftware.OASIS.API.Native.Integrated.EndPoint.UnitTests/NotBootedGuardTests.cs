using System.Reflection;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Exceptions;
using NextGenSoftware.OASIS.API.Native.EndPoint;
using NextGenSoftware.OASIS.STAR.DNA;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.UnitTests
{
    /// <summary>
    /// This test assembly never boots OASIS, so every manager on the native endpoint must refuse access with an
    /// OASISException that names the property, rather than hand out a manager bound to no storage provider.
    /// </summary>
    public class NotBootedGuardTests
    {
        private static readonly string[] OASISApiManagerProperties =
        {
            "Avatars", "OLAND", "NFTs", "Data", "Keys", "Wallets", "Providers", "Search", "ONODE", "ONET",
            "Settings", "Karma", "Map", "Chat", "Messaging", "Competition", "Gifts", "Files", "Social", "Video",
            "Seeds", "Stats", "Provider"
        };

        public static IEnumerable<object[]> OASISApiProperties() =>
            OASISApiManagerProperties.Select(name => new object[] { name });

        public static IEnumerable<object[]> STARApiProperties() =>
            typeof(STARAPI).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetMethod != null && typeof(object) != p.PropertyType
                            && p.Name != nameof(STARAPI.STARDNA) && p.Name != nameof(STARAPI.OASISDNA)
                            && p.Name != nameof(STARAPI.OASISVersion) && p.Name != nameof(STARAPI.IsOASISBooted))
                .Select(p => new object[] { p.Name });

        [Fact]
        public void OASISAPI_ReportsNotBootedByDefault()
        {
            new OASISAPI().IsOASISBooted.Should().BeFalse();
        }

        [Theory]
        [MemberData(nameof(OASISApiProperties))]
        public void OASISAPI_ManagerProperty_ThrowsNamedOASISExceptionBeforeBoot(string propertyName)
        {
            PropertyInfo property = typeof(OASISAPI).GetProperty(propertyName)
                ?? throw new InvalidOperationException($"OASISAPI no longer exposes '{propertyName}'. Update this test with the API change.");

            Action access = () => property.GetValue(new OASISAPI());

            access.Should().Throw<TargetInvocationException>()
                .WithInnerException<OASISException>()
                .Which.Reason.Should().Contain("not booted").And.Contain(propertyName);
        }

        [Fact]
        public void OASISAPI_ExposesEveryManagerThisSuiteCovers()
        {
            // A new manager property must get a guard test: fail loudly instead of silently leaving it uncovered.
            string[] exposed = typeof(OASISAPI).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => p.Name)
                .Where(n => n != nameof(OASISAPI.IsOASISBooted) && n != nameof(OASISAPI.OASISDNA))
                .ToArray();

            exposed.Should().BeEquivalentTo(OASISApiManagerProperties);
        }

        [Fact]
        public void STARAPI_ReportsNotBootedByDefault()
        {
            new STARAPI(new STARDNA()).IsOASISBooted.Should().BeFalse();
        }

        [Fact]
        public void STARAPI_StoresTheSuppliedStarDna()
        {
            STARDNA dna = new STARDNA();
            new STARAPI(dna).STARDNA.Should().BeSameAs(dna);
        }

        [Theory]
        [MemberData(nameof(STARApiProperties))]
        public void STARAPI_ManagerProperty_ThrowsNamedOASISExceptionBeforeBoot(string propertyName)
        {
            STARAPI api = new STARAPI(new STARDNA());
            PropertyInfo property = typeof(STARAPI).GetProperty(propertyName)!;

            Action access = () => property.GetValue(api);

            access.Should().Throw<TargetInvocationException>()
                .WithInnerException<OASISException>()
                .Which.Reason.Should().Contain("not booted").And.Contain(propertyName);
        }

        [Fact]
        public void STARAPI_ExposesManagerProperties()
        {
            STARApiProperties().Should().NotBeEmpty();
        }
    }
}
