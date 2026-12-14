using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Native.EndPoint;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.IntegrationTests
{
    /// <summary>
    /// OASISProviders hands out the typed provider objects. The first read of a provider property must return the
    /// provider itself, not null while a background registration finishes.
    /// </summary>
    [Collection(EndpointCollection.Name)]
    public class ProviderAccessTests
    {
        private readonly LocalStoreEndpointFixture _endpoint;

        public ProviderAccessTests(LocalStoreEndpointFixture endpoint) => _endpoint = endpoint;

        [Fact]
        public void SQLLiteDB_OnFirstRead_ReturnsTheRegisteredSqliteProvider()
        {
            // A fresh OASISAPI has no cached provider, so this is the first read of the property.
            SQLLiteDBOASIS? provider = new OASISAPI().Providers.SQLLiteDB;

            provider.Should().NotBeNull("the first read of a provider property must return the provider, not null");
            provider.Should().BeSameAs(ProviderManager.Instance.GetStorageProvider(ProviderType.SQLLiteDBOASIS));
        }

        [Fact]
        public void SQLLiteDB_OnLaterReads_ReturnsTheSameInstance()
        {
            OASISProviders providers = new OASISAPI().Providers;

            providers.SQLLiteDB.Should().BeSameAs(providers.SQLLiteDB);
        }
    }
}
