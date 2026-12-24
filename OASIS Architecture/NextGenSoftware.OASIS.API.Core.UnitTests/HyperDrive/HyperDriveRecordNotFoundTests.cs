using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    /// <summary>A record is reported absent only when every provider asked said so.</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public async Task LegacyHolonLoadReportsRecordNotFoundOnlyWhenEveryProviderSaidSo(bool primaryAbsent, bool secondaryAbsent, bool absent)
    {
        var dna = CreateDna();
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        var primary = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "absent-primary");
        var secondary = CreateActiveProvider(ProviderType.MongoDBOASIS, "absent-secondary");
        foreach (var (provider, saysAbsent) in new[] { (primary, primaryAbsent), (secondary, secondaryAbsent) })
        {
            provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(new OASISResult<IHolon> { IsError = true, Message = saysAbsent ? "not found" : "unavailable",
                    ErrorCode = saysAbsent ? OASISResultErrorCodes.RecordNotFound : null });
            providers.RegisterProvider(provider.Object).Should().BeTrue();
        }
        providers.SetAndActivateCurrentStorageProvider(primary.Object).IsError.Should().BeFalse();
        providers.SetAndReplaceAutoFailOverListForProviders(new[] { new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS),
            new EnumValue<ProviderType>(ProviderType.MongoDBOASIS) }).IsError.Should().BeFalse();

        var result = await new HolonManager(null, dna, providers).LoadHolonAsync(Guid.NewGuid(), providerType: ProviderType.SQLLiteDBOASIS);

        result.Result.Should().BeNull();
        (result.ErrorCode == OASISResultErrorCodes.RecordNotFound).Should().Be(absent);
    }
}
