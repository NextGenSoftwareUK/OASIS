using System.Text.Json;
using DuckDB.NET.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class CqlMotherDuckHostedAdmissionTests
{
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
        var adapter = Assert.IsType<NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS.MotherDuckQuerySource>(profile.Storage);
        Assert.False(CqlV1Compiler.Supported(ProviderType.MotherDuckOASIS));
        var catalogue = Assert.IsType<CqlPublicReadCatalogue>(container.GetRequiredKeyedService<ICqlReadAccessPolicy>(
            ProviderType.MotherDuckOASIS));
        Assert.Equal(ProviderType.MotherDuckOASIS, catalogue.Provider);
        var actor = Guid.NewGuid();
        var access = catalogue.Authorize(actor, catalogue.Provider);
        Assert.False(access.IsError, access.ErrorCode);
        var request = JsonSerializer.Deserialize<CqlV1Request>(
            """{"provider":"MotherDuckOASIS","orderBy":"None","take":1,"filters":[{"field":"Id","scalar":"Guid","operator":"Equal","value":"3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5"}]}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.True(adapter.AdmitsPublicIdentityLookup(CqlV1Compiler.Compile(request, actor, catalogue.Provider, access.Result)));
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

    [Theory]
    [InlineData("{}", typeof(InvalidOperationException))]
    [InlineData("""{"MotherDuckOASIS":["f94dc748-ee10-4d4e-8c19-8252d07456fb"]}""", typeof(ArgumentException))]
    public void MotherDuckRequiresTheProbeToBeInThePublicCatalogue(string catalogue, Type exceptionType)
    {
        var configuration = new ConfigurationBuilder().AddConfiguration(MotherDuckConfiguration())
            .AddInMemoryCollection(new Dictionary<string, string?> { [CqlPublicReadCatalogue.ConfigurationKey] = catalogue })
            .Build();
        var services = new ServiceCollection();
        services.AddReviewedNetworkReadSources(configuration, sandboxEnabled: true);
        CqlPublicReadCatalogue.Enroll(services, configuration);
        using var container = services.BuildServiceProvider();

        Assert.Throws(exceptionType, () => { _ = container.GetServices<CqlReadSourceProfile>(); });
    }

    [Fact]
    public async Task Web4DuckDbClientOpensARealEngineAndReadsABoundValue()
    {
        await using var database = new DuckDBConnection("Data Source=:memory:");
        await database.OpenAsync();
        await using var query = database.CreateCommand();
        query.CommandText = "SELECT version()";
        Assert.StartsWith("v1.4.4", Assert.IsType<string>(await query.ExecuteScalarAsync()));

        query.CommandText = "SELECT $probe::VARCHAR";
        query.Parameters.Add(new DuckDBParameter("probe", "motherduck-web4"));
        Assert.Equal("motherduck-web4", await query.ExecuteScalarAsync());
    }

    private static IConfiguration MotherDuckConfiguration(string? probe = "3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5")
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CQL_MOTHERDUCK_QUERY_DATABASE"] = "oasis_teaching",
            ["CQL_MOTHERDUCK_QUERY_READER_TOKEN"] = "registration-test-value",
            ["CQL_MOTHERDUCK_QUERY_PROBE_ID"] = probe,
            [CqlPublicReadCatalogue.ConfigurationKey] = "{\"MotherDuckOASIS\":[\"3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5\"]}"
        }).Build();
}
