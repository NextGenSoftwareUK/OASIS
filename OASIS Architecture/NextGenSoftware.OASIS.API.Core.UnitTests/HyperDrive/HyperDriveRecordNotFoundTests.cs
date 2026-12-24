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
    /// <summary>The first provider asked decides whether a record is absent.</summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public async Task LegacyHolonLoadTakesAbsenceFromTheFirstProvider(bool primaryAbsent, bool secondaryAbsent, bool absent)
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

    [Fact]
    public async Task LegacyHolonLoadFoundOnFailoverCarriesNoNotFoundCode()
    {
        var dna = CreateDna();
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        var primary = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "missing-primary");
        var secondary = CreateActiveProvider(ProviderType.MongoDBOASIS, "holding-secondary");
        var holon = new Holon { Id = Guid.NewGuid() };
        foreach (var (provider, answer) in new[]
        {
            (primary, new OASISResult<IHolon> { IsError = true, Message = "not found", ErrorCode = OASISResultErrorCodes.RecordNotFound }),
            (secondary, new OASISResult<IHolon>(holon))
        })
        {
            provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(answer);
            providers.RegisterProvider(provider.Object).Should().BeTrue();
        }
        providers.SetAndActivateCurrentStorageProvider(primary.Object).IsError.Should().BeFalse();
        providers.SetAndReplaceAutoFailOverListForProviders(new[] { new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS),
            new EnumValue<ProviderType>(ProviderType.MongoDBOASIS) }).IsError.Should().BeFalse();

        var result = await new HolonManager(null, dna, providers).LoadHolonAsync(holon.Id, loadChildren: false, providerType: ProviderType.SQLLiteDBOASIS);

        result.Result.Should().BeSameAs(holon);
        result.ErrorCode.Should().NotBe(OASISResultErrorCodes.RecordNotFound);
    }
}
