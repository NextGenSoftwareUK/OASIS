using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class CqlPublicReadCatalogueTests
{
    [Fact]
    public void EverySupportedReadProviderCanBeEnrolledTogether()
    {
        var providers = Enum.GetValues<ProviderType>().Distinct()
            .Where(CqlV1Compiler.SupportedReadProfile).ToArray();
        Assert.True(providers.Length > 16);
        var json = JsonSerializer.Serialize(providers.ToDictionary(
            provider => provider.ToString(), _ => new[] { Guid.NewGuid() }));
        var services = new ServiceCollection();
        CqlPublicReadCatalogue.Enroll(services, Configuration(json));
        using var container = services.BuildServiceProvider();
        foreach (var provider in providers)
            Assert.Equal(provider, Assert.IsType<CqlPublicReadCatalogue>(
                container.GetRequiredKeyedService<ICqlReadAccessPolicy>(provider)).Provider);
    }

    [Theory]
    [InlineData("{\"WakuOASIS\":[],\"WakuOASIS\":[]}")]
    [InlineData("{\"UnknownOASIS\":[]}")]
    [InlineData("{\"WakuOASIS\":[\"00000000-0000-0000-0000-000000000000\"]}")]
    public void InvalidConfigurationAddsNoPolicies(string json)
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentException>(() => CqlPublicReadCatalogue.Enroll(services, Configuration(json)));
        Assert.Empty(services);
    }

    [Fact]
    public void ConfigurationByteBudgetStillApplies()
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentException>(() => CqlPublicReadCatalogue.Enroll(
            services, Configuration(new string(' ', 32769) + "{}")));
        Assert.Empty(services);
    }

    [Fact]
    public void MotherDuckRegistersAnExplicitReadProfileAndPublicCatalogue()
    {
        var services = new ServiceCollection();
        var config = MotherDuckConfiguration();
        services.AddReviewedNetworkReadSources(config, sandboxEnabled: true);
        CqlPublicReadCatalogue.Enroll(services, config);

        using var container = services.BuildServiceProvider();
        var profile = Assert.Single(container.GetServices<CqlReadSourceProfile>(),
            source => source.Storage.ProviderType.Value == ProviderType.MotherDuckOASIS);
        Assert.IsType<NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS.MotherDuckQuerySource>(profile.Storage);
        Assert.False(CqlV1Compiler.Supported(ProviderType.MotherDuckOASIS));
        Assert.Equal(ProviderType.MotherDuckOASIS,
            Assert.IsType<CqlPublicReadCatalogue>(container.GetRequiredKeyedService<ICqlReadAccessPolicy>(
                ProviderType.MotherDuckOASIS)).Provider);
    }

    [Theory]
    [InlineData(false, "3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5")]
    [InlineData(true, "00000000-0000-0000-0000-000000000000")]
    [InlineData(true, null)]
    public void MotherDuckRejectsDisabledSandboxOrInvalidProbe(bool sandboxEnabled, string? probe)
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() =>
            services.AddReviewedNetworkReadSources(MotherDuckConfiguration(probe), sandboxEnabled));
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(CqlReadSourceProfile));
    }

    private static IConfiguration MotherDuckConfiguration(string? probe = "3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5")
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CQL_MOTHERDUCK_QUERY_DATABASE"] = "oasis_teaching",
            ["CQL_MOTHERDUCK_QUERY_READER_TOKEN"] = "registration-test-value",
            ["CQL_MOTHERDUCK_QUERY_PROBE_ID"] = probe,
            [CqlPublicReadCatalogue.ConfigurationKey] = "{\"MotherDuckOASIS\":[\"3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5\"]}"
        }).Build();

    private static IConfiguration Configuration(string json) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
            { [CqlPublicReadCatalogue.ConfigurationKey] = json }).Build();
}
