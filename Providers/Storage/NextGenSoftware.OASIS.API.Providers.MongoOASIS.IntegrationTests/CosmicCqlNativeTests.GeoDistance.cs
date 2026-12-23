using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.IntegrationTests;

public sealed partial class CosmicCqlNativeTests
{
    /// <summary>The native haversine radius predicate admits a point about 0.3 km from the centre and refuses it for a 0.1 km radius.</summary>
    [Theory]
    [InlineData(1.0, true)]
    [InlineData(0.1, false)]
    public Task NativeGeoDistanceWithinKilometresFiltersByGreatCircleRadius(double kilometres, bool expected)
        => WithMongoGraph(async fixture =>
        {
            var id = fixture.Root.Id;
            var source = CosmicQuery<ScalarMustNotConstruct>.Create().Where(row => row.Id == id
                && CosmicQueryGeo.WithinKilometres(CosmicQueryMetadata.Value<double>(row, "lat"),
                    CosmicQueryMetadata.Value<double>(row, "lon"), 51.5074, -0.1278, kilometres));
            Assert.False(source.IsError, source.Message);
            var selected = source.Select(row => CosmicQueryMetadata.Value<double>(row, "lat"));
            Assert.False(selected.IsError, selected.Message);
            var result = await Manager(fixture.Provider).ExecuteProjectionQueryAsync(ProjectionPlan(fixture.Provider, selected.Result),
                new ICosmicQueryStorageProvider[] { fixture.Provider });
            Assert.False(result.IsError, result.Message + result.Exception);
            Assert.Equal(expected ? 1 : 0, Assert.Single(result.Result.Providers).Rows.Count());
        }, width: 0, configure: root => { root.MetaData["lat"] = 51.5100; root.MetaData["lon"] = -0.1300; });
}
