using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class CqlNileHostedAdmissionTests
{
    private const string Host = "us-west-2.db.thenile.dev";
    private const string Database = "oasis_teaching";
    private const string Probe = "3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5";

    [Fact]
    public void RegisteredNileBindsTheReviewedTlsEndpointWithoutOpeningAConnection()
    {
        using var container = HostServices(Host, Database, "VerifyFull", Probe);
        var profile = Assert.Single(container.GetServices<CqlReadSourceProfile>(),
            source => source.Storage.ProviderType.Value == ProviderType.NileOASIS);
        Assert.IsType<NileHostedQuerySource>(profile.Storage);
        Assert.False(profile.Storage.IsProviderActivated);
        Assert.True(CqlV1Compiler.SupportedReadProfile(ProviderType.NileOASIS));
        Assert.False(CqlV1Compiler.Supported(ProviderType.NileOASIS));
    }

    [Theory]
    [InlineData(Host, Database, "Require")]
    [InlineData("db.thenile.dev", Database, "VerifyFull")]
    [InlineData(Host, "different_database", "VerifyFull")]
    public void RegisteredNileRejectsAnUnverifiedOrDifferentConnection(string host, string database, string sslMode)
    {
        using var container = HostServices(host, database, sslMode, Probe);
        Assert.Throws<ArgumentException>(() => { _ = container.GetServices<CqlReadSourceProfile>(); });
    }

    [Fact]
    public void RegisteredNileRequiresTheProbeInThePublicCatalogue()
    {
        using var container = HostServices(Host, Database, "VerifyFull", "f94dc748-ee10-4d4e-8c19-8252d07456fb");
        Assert.Throws<InvalidOperationException>(() => { _ = container.GetServices<CqlReadSourceProfile>(); });
    }

    private static ServiceProvider HostServices(string host, string database, string sslMode, string probe)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CQL_NILE_QUERY_HOST"] = Host,
            ["CQL_NILE_QUERY_DATABASE"] = Database,
            ["CQL_NILE_QUERY_CONNECTION_STRING"] =
                $"Host={host};Database={database};Username=teaching_reader;Password=registration-test-value;SSL Mode={sslMode}",
            ["CQL_NILE_QUERY_PROBE_ID"] = probe,
            [CqlPublicReadCatalogue.ConfigurationKey] = """{"NileOASIS":["3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5"]}"""
        }).Build();
        var services = new ServiceCollection();
        services.AddReviewedNetworkReadSources(configuration, sandboxEnabled: true);
        CqlPublicReadCatalogue.Enroll(services, configuration);
        return services.BuildServiceProvider();
    }
}
