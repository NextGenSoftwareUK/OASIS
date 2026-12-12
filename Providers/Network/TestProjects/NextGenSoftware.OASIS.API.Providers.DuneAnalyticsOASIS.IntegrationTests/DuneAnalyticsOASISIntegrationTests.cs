using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS.IntegrationTests
{
    /// <summary>
    /// Real calls to the live DuneAnalytics endpoint. Environment variables:
    ///   OASIS_DUNEANALYTICS_API_KEY: Dune API key.
    ///   OASIS_DUNEANALYTICS_QUERY_ID: Numeric id of a saved Dune query to execute (uses Dune credits).
    /// A missing required variable fails the test (never skipped).
    /// </summary>
    [TestClass]
    public class DuneAnalyticsOASISIntegrationTests
    {
        private static string Req(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value)) Assert.Fail($"Required environment variable {name} is not set.");
            return value;
        }

        private static string Opt(string name, string defaultValue)
        {
            var value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
        }

        private static DuneAnalyticsOASIS Create() => new DuneAnalyticsOASIS(Req("OASIS_DUNEANALYTICS_API_KEY"));

        private static async Task<DuneAnalyticsOASIS> ActivatedAsync()
        {
            var provider = Create();
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, activation.Message);
            Assert.IsTrue(activation.Result);
            Assert.IsTrue(provider.IsProviderActivated);
            return provider;
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_activates_and_deactivates()
        {
            var provider = await ActivatedAsync();
            var deactivation = await provider.DeActivateProviderAsync();
            Assert.IsFalse(deactivation.IsError, deactivation.Message);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_SavedQueriesList()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAvatarByProviderKeyAsync("oasis");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x.MetaData.ContainsKey("queries"), "Unexpected result: " + $"queries={x.MetaData["queries"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_ExecuteSavedQuery()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync(Req("OASIS_DUNEANALYTICS_QUERY_ID"));
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["row_count"]?.ToString()), "Unexpected result: " + $"rows={x.MetaData["row_count"]}");
        }
    }
}
