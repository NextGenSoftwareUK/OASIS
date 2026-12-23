using System.Net;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Enums;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Requests;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxGeocoding;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxIsochrone;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxMaps;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS.UnitTests;

/// <summary>
/// Caller text sent to Mapbox stays inside one escaped path segment or query value, and routing profiles come only from
/// the fixed table. Requests go to an in-process handler; nothing is sent to Mapbox.
/// </summary>
[TestClass]
public sealed class MapboxRequestPathTests
{
    [TestMethod]
    public async Task SearchTextCannotChangeTheRequestPath()
    {
        var http = new RecordingHandler();
        var service = new MapboxGeocodingService("pk.test", http);

        await service.GetForwardGeocoding(new GetForwardGeocodingRequest
        {
            Endpoint = GeocodingEndpoint.MapboxPlaces, SearchText = "x/../../tokens?"
        });

        var uri = http.Requests.Single();
        Assert.AreEqual("api.mapbox.com", uri.Host);
        Assert.AreEqual("/geocoding/v5/mapbox.places/x%2F..%2F..%2Ftokens%3F.json", uri.AbsolutePath);
        Assert.AreEqual("?access_token=pk.test", uri.Query);
    }

    [TestMethod]
    public async Task BatchSearchTextIsEscapedPerQuery()
    {
        var http = new RecordingHandler("[]");
        var service = new MapboxGeocodingService("pk.test", http);

        await service.GetForwardBatchGeocoding(new GetForwardBatchGeocodingRequest
        {
            Endpoint = GeocodingEndpoint.MapboxPlaces, SearchText = new List<string> { "a;b", "c/d" }
        });

        Assert.AreEqual("/geocoding/v5/mapbox.places/a%3Bb;c%2Fd.json", http.Requests.Single().AbsolutePath);
    }

    [TestMethod]
    public async Task IsochroneUsesTheProfileTableAndEscapesTheContours()
    {
        var http = new RecordingHandler();
        var service = new MapboxIsochrone("pk.test", http);

        await service.GetIsochrone(new GetIsochroneRequest
        {
            RoutingProfile = RoutingProfile.MapboxWalking,
            Coordinate = new Coordinate { Longitude = -0.1276m, Latitude = 51.5072m },
            ContoursMeters = "500&access_token=other"
        });

        var uri = http.Requests.Single();
        Assert.AreEqual("/isochrone/v1/mapbox/walking/-0.1276,51.5072", uri.AbsolutePath);
        Assert.AreEqual("?contours_meters=500%26access_token%3Dother&access_token=pk.test", uri.Query);
    }

    [TestMethod]
    public async Task AProfileOutsideTheTableIsNeverSent()
    {
        var http = new RecordingHandler();
        var service = new MapboxIsochrone("pk.test", http);

        var result = await service.GetIsochrone(new GetIsochroneRequest
        {
            RoutingProfile = (RoutingProfile)99, Coordinate = new Coordinate { Longitude = 1, Latitude = 2 }, ContoursMeters = "5"
        });

        Assert.AreEqual(ResponseStatusCode.Fail, result.StatusCode);
        Assert.AreEqual(0, http.Requests.Count);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => MapboxUrl.Profile((RoutingProfile)99));
    }

    [TestMethod]
    public async Task TilesetAndStyleNamesStayInsideTheirSegments()
    {
        var http = new RecordingHandler();
        var service = new MapboxMapService("pk.test", http);

        await service.GetStaticTileMap(new GetStaticTileRequest { Username = "me/../../x", StyleId = "s?y", TileSize = 512, Z = 1, X = 2, Y = 3 });

        Assert.AreEqual("/styles/v1/me%2F..%2F..%2Fx/s%3Fy/tiles/512/1/2/3@2x", http.Requests.Single().AbsolutePath);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly string _body;
        public RecordingHandler(string body = "{}") => _body = body;
        public List<Uri> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_body, Encoding.UTF8, "application/json") });
        }
    }
}
