using System;
using NextGenSoftware.OASIS.Web9.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.Web9.Core.UnitTests
{
    public class LayerAddressTests
    {
        [Theory]
        [InlineData("https://dev.example/", "https://dev.example")]
        [InlineData("   ", "https://api.web7.oasisomniverse.one")]
        [InlineData(null, "https://api.web7.oasisomniverse.one")]
        public void TheSettingElseTheDefault(string set, string expected)
        {
            string before = Environment.GetEnvironmentVariable("WEB7_API_BASE_URL");
            try
            {
                Environment.SetEnvironmentVariable("WEB7_API_BASE_URL", set);
                Assert.Equal(expected, SingularityAggregationManager.LayerAddress("WEB7"));
            }
            finally { Environment.SetEnvironmentVariable("WEB7_API_BASE_URL", before); }
        }
    }
}
