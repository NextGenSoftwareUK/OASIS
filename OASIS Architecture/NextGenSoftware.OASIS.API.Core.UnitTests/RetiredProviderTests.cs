using System;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    public class RetiredProviderTests
    {
        [Theory]
        [InlineData("ZapperOASIS")]
        [InlineData("GaladrielOASIS")]
        [InlineData("LensV2OASIS")]
        [InlineData("OpenZeppelinDefenderOASIS")]
        public async Task SelectingARetiredProviderReturnsAClearError(string name)
        {
            var type = Enum.Parse<ProviderType>(name);
            RetiredProviders.IsRetired(type, out var message).Should().BeTrue();
            message.Should().Contain(name).And.Contain("retired");

            var selected = ProviderManager.Instance.ResolveStorageProvider(type);
            selected.IsError.Should().BeTrue();
            selected.Message.Should().Contain("retired");

            var selectedAsync = await ProviderManager.Instance.ResolveStorageProviderAsync(type);
            selectedAsync.IsError.Should().BeTrue();
            selectedAsync.Message.Should().Contain("retired");
        }

        [Fact]
        public void LiveProvidersAreNotRetired()
        {
            RetiredProviders.IsRetired(ProviderType.LensOASIS, out var message).Should().BeFalse();
            message.Should().BeNull();
        }

        // Stored data holds the number, so retiring a provider must never move it or its neighbours.
        [Theory]
        [InlineData("ZapperOASIS", "BlockscoutOASIS", "OpenZeppelinDefenderOASIS")]
        [InlineData("GaladrielOASIS", "BittensorOASIS", "RitualOASIS")]
        [InlineData("LensV2OASIS", "PolybaseOASIS", "SuiZkLoginOASIS")]
        [InlineData("OpenZeppelinDefenderOASIS", "ZapperOASIS", "GelatoNetworkOASIS")]
        public void RetiredMembersKeepTheirPosition(string retired, string before, string after)
        {
            var value = (int)Enum.Parse<ProviderType>(retired);
            ((int)Enum.Parse<ProviderType>(before)).Should().Be(value - 1);
            ((int)Enum.Parse<ProviderType>(after)).Should().Be(value + 1);
        }
    }
}
