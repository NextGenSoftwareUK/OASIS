using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Native.EndPoint;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.IntegrationTests
{
    [Collection(EndpointCollection.Name)]
    public class BootAndManagersTests
    {
        private readonly LocalStoreEndpointFixture _endpoint;

        public BootAndManagersTests(LocalStoreEndpointFixture endpoint) => _endpoint = endpoint;

        [Fact]
        public void Boot_AgainstLocalSqliteStore_Succeeds()
        {
            _endpoint.BootResult.IsError.Should().BeFalse(_endpoint.BootResult.Message);
            _endpoint.BootResult.Result.Should().BeTrue();
            _endpoint.Api.IsOASISBooted.Should().BeTrue();
            _endpoint.Api.OASISDNA.Should().NotBeNull();
        }

        [Fact]
        public void Boot_ActivatesTheSqliteProviderAsTheCurrentStorageProvider()
        {
            ProviderManager.Instance.CurrentStorageProvider.Should().NotBeNull();
            ProviderManager.Instance.CurrentStorageProvider.ProviderType.Value.Should().Be(ProviderType.SQLLiteDBOASIS);
            File.Exists(_endpoint.DatabasePath).Should().BeTrue("the SQLite provider must create its database in the temp folder, not in the working directory");
        }

        [Fact]
        public void BootingAgain_OnTheSameProcess_ReportsSuccessWithoutRebooting()
        {
            OASISResult<bool> second = _endpoint.Api.BootOASIS("", "", _endpoint.DnaPath, false);

            second.IsError.Should().BeFalse(second.Message);
            second.Result.Should().BeTrue();
        }

        [Fact]
        public void ABrandNewOASISAPIInstance_SeesTheProcessWideBoot()
        {
            new OASISAPI().IsOASISBooted.Should().BeTrue();
        }

        [Fact]
        public void Managers_ResolveAfterBoot_AndAreCachedPerInstance()
        {
            OASISAPI api = _endpoint.Api;

            api.Avatars.Should().NotBeNull().And.BeSameAs(api.Avatars);
            api.Data.Should().NotBeNull().And.BeSameAs(api.Data);
            api.Keys.Should().NotBeNull().And.BeSameAs(api.Keys);
            api.Wallets.Should().NotBeNull().And.BeSameAs(api.Wallets);
            api.Search.Should().NotBeNull();
            api.Provider.Should().BeSameAs(ProviderManager.Instance);
            api.Providers.Should().NotBeNull().And.BeSameAs(api.Providers);
        }

        [Fact]
        public void BootingWithAMissingDnaFile_ReturnsAnErrorResultNamingTheFile()
        {
            // A separate OASISAPI instance still reaches the already-booted process, so the missing-file path is
            // exercised through the loader directly.
            string missing = Path.Combine(_endpoint.WorkDirectory, "does-not-exist.json");

            OASISResult<NextGenSoftware.OASIS.API.DNA.OASISDNA> load = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.LoadDNA(missing);

            load.IsError.Should().BeTrue();
            load.Message.Should().Contain(missing);
        }
    }
}
