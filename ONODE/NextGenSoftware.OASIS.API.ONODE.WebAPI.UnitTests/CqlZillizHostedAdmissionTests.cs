using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using NextGenSoftware.OASIS.API.Providers.ZillizOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class CqlZillizHostedAdmissionTests
{
    private const string Probe = "3ffdabbb-f3d0-4076-b0dd-f7240a32f1a5";
    private const string ReviewedOrigin = "https://reviewed.serverless.us-east-1.vectordb.zillizcloud.com";

    [Fact]
    public void RegisteredZillizAdmitsOnlyTheReviewedTypedGuid()
    {
        var services = new ServiceCollection();
        var configuration = Configuration(ReviewedOrigin, Probe);
        services.AddReviewedNetworkReadSources(configuration, sandboxEnabled: true);
        CqlPublicReadCatalogue.Enroll(services, configuration);
        using var container = services.BuildServiceProvider();

        const ProviderType provider = ProviderType.ZillizOASIS;
        var profile = Assert.Single(container.GetServices<CqlReadSourceProfile>(),
            source => source.Storage.ProviderType.Value == provider);
        var adapter = Assert.IsType<ZillizQuerySource>(profile.Storage);
        var actor = Guid.NewGuid();
        var access = container.GetRequiredKeyedService<ICqlReadAccessPolicy>(provider).Authorize(actor, provider);
        Assert.False(access.IsError, access.ErrorCode);
        Assert.False(CqlV1Compiler.Supported(provider));

        CqlV1Request Request(Guid key) => JsonSerializer.Deserialize<CqlV1Request>(JsonSerializer.Serialize(new
        {
            provider = provider.ToString(),
            orderBy = "None",
            take = 1,
            filters = new[] { new { field = "Id", scalar = "Guid", @operator = "Equal", value = key } }
        }), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.True(adapter.AdmitsPublicIdentityLookup(CqlV1Compiler.Compile(
            Request(Guid.Parse(Probe)), actor, provider, access.Result)));
        Assert.False(adapter.AdmitsPublicIdentityLookup(CqlV1Compiler.Compile(
            Request(Guid.NewGuid()), actor, provider, access.Result)));
        Assert.False(adapter.IsProviderActivated);
    }

    [Theory]
    [InlineData("https://example.com/", Probe)]
    [InlineData(ReviewedOrigin, "f94dc748-ee10-4d4e-8c19-8252d07456fb")]
    public void RegisteredZillizRejectsUnreviewedOriginOrProbe(string origin, string probe)
    {
        var services = new ServiceCollection();
        var configuration = Configuration(origin, probe);
        services.AddReviewedNetworkReadSources(configuration, sandboxEnabled: true);
        CqlPublicReadCatalogue.Enroll(services, configuration);
        using var container = services.BuildServiceProvider();

        Assert.Throws<ArgumentException>(() => { _ = container.GetServices<CqlReadSourceProfile>(); });
    }

    private static IConfiguration Configuration(string origin, string probe) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CQL_ZILLIZ_QUERY_ORIGIN"] = origin,
            ["CQL_ZILLIZ_QUERY_READER_TOKEN"] = "registration-test-value",
            ["CQL_ZILLIZ_QUERY_PROBE_ID"] = probe,
            [CqlPublicReadCatalogue.ConfigurationKey] = JsonSerializer.Serialize(new Dictionary<string, string[]>
            {
                [nameof(ProviderType.ZillizOASIS)] = new[] { Probe }
            })
        }).Build();
}
