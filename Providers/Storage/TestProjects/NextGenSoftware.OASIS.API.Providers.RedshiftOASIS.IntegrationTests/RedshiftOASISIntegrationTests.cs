using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.RedshiftOASIS;

namespace NextGenSoftware.OASIS.API.Providers.RedshiftOASIS.IntegrationTests
{
    [TestClass]
    public class RedshiftOASISIntegrationTests
    {
        private RedshiftOASIS _provider = null!;
        private static readonly string connStr = Environment.GetEnvironmentVariable("REDSHIFT_CONN") ?? "Host=localhost;Port=5439;Database=oasis;Username=oasis;Password=pw";

        [TestInitialize]
        public void Setup()
        {
            _provider = new RedshiftOASIS(connStr);
            _provider.ActivateProvider();
        }

        [TestMethod]
        public async Task SaveAvatar_ShouldReturnSuccessResult()
        {
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "redshift-test-user", Email = "redshift@test.com" };
            var result = await _provider.SaveAvatarAsync(avatar);
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsNotNull(result.Result);
        }

        [TestMethod]
        public async Task LoadAvatar_ThatDoesNotExist_ShouldBeReportedAsNotFound()
        {
            var result = await _provider.LoadAvatarAsync(Guid.NewGuid());
            Assert.IsTrue(result.IsError);
            Assert.AreEqual(NextGenSoftware.OASIS.Common.OASISResultErrorCodes.RecordNotFound, result.ErrorCode);
        }

        [TestMethod]
        public async Task SaveHolon_ShouldReturnSuccessResult()
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = "Redshift Test Holon" };
            var result = await _provider.SaveHolonAsync(holon);
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsNotNull(result.Result);
        }

        [TestMethod]
        public async Task LoadHolon_ShouldReturnResult()
            => Assert.IsNotNull(await _provider.LoadHolonAsync(Guid.NewGuid()));

        [TestCleanup]
        public void Cleanup()
        {
            if (_provider != null && _provider.IsProviderActivated)
                _provider.DeActivateProvider();
        }
    }
}
