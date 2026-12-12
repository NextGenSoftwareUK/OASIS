using System.Linq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class CqlCertifiedCapabilitiesTests
{
    [Fact]
    public void CertifiedMatrixLoadsAndAgreesWithItsOwnCounts()
    {
        var matrix = CqlCertifiedCapabilities.Describe(null);
        Assert.Equal(11, matrix.FeatureOrder.Count);
        Assert.NotEmpty(matrix.Providers);
        foreach (var provider in matrix.Providers)
        {
            Assert.Equal(matrix.FeatureOrder, provider.Features.Keys.ToArray());
            Assert.All(provider.Features.Values, state => Assert.Contains(state, new[] { "native", "refused", "notStarted" }));
            Assert.Equal(provider.Features.Values.Count(state => state == "native"), provider.NativeCount);
            Assert.False(provider.HostedHere);
            var expectedTier = provider.NativeCount == 11 && provider.EvidenceRuns.Count > 0 ? "gold"
                : provider.NativeCount >= 6 && provider.EvidenceRuns.Count > 0 ? "silver" : "bronze";
            Assert.Equal(expectedTier, provider.CqlTier);
            Assert.Equal("atomic", provider.WriteConsistency[0]);
            Assert.All(provider.WriteConsistency, item => Assert.Contains(item, matrix.WriteConsistencyClasses.Keys));
        }
        var postgres = Assert.Single(matrix.Providers, provider => provider.Provider == "PostgreSQL");
        Assert.Equal(11, postgres.NativeCount);
        Assert.NotEmpty(postgres.EvidenceRuns);
        var redis = Assert.Single(matrix.Providers, provider => provider.Provider == "Redis");
        Assert.Equal("refused", redis.Features["TextEquality"]);
        Assert.Equal("bronze", redis.CqlTier); Assert.Equal("gold", postgres.CqlTier);
        Assert.Contains("scope", matrix.Tiers.Keys);
    }

    [Fact]
    public void HostedSourcesAreMatchedByProductName()
    {
        var hosted = new[]
        {
            new CqlHostedSourceDescription("PostgreSQLOASIS", false, true, true, "And, Or", null),
            new CqlHostedSourceDescription("CouchDBOASIS", true, false, false, null, "CQL_SOURCE_NOT_READY")
        };
        var matrix = CqlCertifiedCapabilities.Describe(hosted);
        var postgres = matrix.Providers.Single(provider => provider.Provider == "PostgreSQL");
        Assert.True(postgres.HostedHere); Assert.True(postgres.AvailableHere); Assert.Equal("And, Or", postgres.LiveFeatures);
        var couch = matrix.Providers.Single(provider => provider.Provider == "CouchDB");
        Assert.True(couch.HostedHere); Assert.False(couch.AvailableHere);
        Assert.False(matrix.Providers.Single(provider => provider.Provider == "Redis").HostedHere);
    }
}
