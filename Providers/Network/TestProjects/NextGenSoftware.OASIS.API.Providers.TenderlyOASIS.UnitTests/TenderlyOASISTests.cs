using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

namespace NextGenSoftware.OASIS.API.Providers.TenderlyOASIS.UnitTests
{
    [TestClass]
    public class TenderlyOASISTests
    {
        [TestMethod]
        public void Constructor_DeclaresTenderlyNetworkProvider()
        {
            var provider = new TenderlyOASIS("test-access-key", "acct", "proj");
            Assert.AreEqual("TenderlyOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.TenderlyOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task LoadAllHolons_WithoutAccountSlug_IsAConfigurationError()
        {
            var provider = new TenderlyOASIS("test-access-key");
            var result = await provider.LoadAllHolonsAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
            StringAssert.Contains(result.Message, "accountSlug");
        }

        [TestMethod]
        public async Task SaveHolon_WithNonNumericGas_FailsBeforeAnyRequest()
        {
            var provider = new TenderlyOASIS("test-access-key");
            var holon = new Holon { Name = "sim" };
            holon.MetaData["gas"] = "not-a-number";
            var result = await provider.SaveHolonAsync(holon);
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
            Assert.AreEqual(Guid.Empty, holon.Id, "A failed simulation must not assign an id.");
        }

        [TestMethod]
        public async Task SearchWithoutAddressOrQuery_ReturnsEmptyResultsWithoutError()
        {
            var provider = new TenderlyOASIS("test-access-key");
            var result = await provider.SearchAsync(new SearchParams());
            Assert.IsFalse(result.IsError);
            Assert.AreEqual(0, result.Result.SearchResultHolons.Count);
        }

        [TestMethod]
        public async Task GuidKeyedAndAvatarWriteOperations_AreRefused()
        {
            var provider = new TenderlyOASIS("test-access-key");
            Assert.IsTrue((await provider.LoadHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
        }

        [TestMethod]
        public async Task Import_ReportsAFailedSimulationInsteadOfSucceeding()
        {
            var provider = new TenderlyOASIS("test-access-key");
            var holon = new Holon { Name = "bad gas" };
            holon.MetaData["gas"] = "not-a-number";
            var result = await provider.ImportAsync(new[] { holon });
            Assert.IsTrue(result.IsError, "A holon whose simulation could not be built must fail the import.");
            Assert.IsFalse(result.Result);
            StringAssert.Contains(result.Message, "ImportAsync failed");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_ActivationWithAnInvalidAccessKey_IsRejected()
        {
            var provider = new TenderlyOASIS("invalid-access-key");
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
        }
    }
}
