using System;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class PrimaryStorageStartupCheckTests
    {
        private static readonly ProviderType[] Providers = { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS };

        [Fact]
        public void Primary_provider_active_starts()
            => FluentActions.Invoking(() => PrimaryStorageStartupCheck.Require(ProviderType.MongoDBOASIS, Providers, "")).Should().NotThrow();

        [Theory]
        [InlineData(ProviderType.SQLLiteDBOASIS)]
        [InlineData(null)]
        public void Any_other_active_provider_stops_start_up(ProviderType? active)
            => FluentActions.Invoking(() => PrimaryStorageStartupCheck.Require(active, Providers, "why"))
                .Should().Throw<InvalidOperationException>().WithMessage("*MongoDBOASIS*why*");

        [Fact]
        public void No_configured_provider_stops_start_up()
            => FluentActions.Invoking(() => PrimaryStorageStartupCheck.Require(null, Array.Empty<ProviderType>(), ""))
                .Should().Throw<InvalidOperationException>();
    }
}
