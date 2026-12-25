using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Enums;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS
{
    /// <summary>
    /// Builds Mapbox API request paths. Caller text (search text, tileset, style, user name, overlay) is always one escaped
    /// path segment or one escaped query value, so it can never add a path segment, a dot segment or a query parameter.
    /// Routing profiles, geocoding endpoints and tile formats come only from the fixed tables here.
    /// </summary>
    internal static class MapboxUrl
    {
        internal const string BaseAddress = "https://api.mapbox.com/";

        private static readonly IReadOnlyDictionary<RoutingProfile, string> Profiles = new Dictionary<RoutingProfile, string>
        {
            [RoutingProfile.MapboxDrivingTraffic] = "mapbox/driving-traffic",
            [RoutingProfile.MapboxDriving] = "mapbox/driving",
            [RoutingProfile.MapboxWalking] = "mapbox/walking",
            [RoutingProfile.MapboxCycling] = "mapbox/cycling"
        };

        private static readonly IReadOnlyDictionary<GeocodingEndpoint, string> GeocodingEndpoints = new Dictionary<GeocodingEndpoint, string>
        {
            [GeocodingEndpoint.MapboxPlaces] = "mapbox.places",
            [GeocodingEndpoint.MapboxPlacesPermanent] = "mapbox.places-permanent"
        };

        private static readonly IReadOnlyDictionary<RasterTileFormat, string> RasterFormats = new Dictionary<RasterTileFormat, string>
        {
            [RasterTileFormat.GridJson] = ".grid.json", [RasterTileFormat.Png] = ".png", [RasterTileFormat.Png32] = ".png32",
            [RasterTileFormat.Png64] = ".png64", [RasterTileFormat.Png128] = ".png128", [RasterTileFormat.Png256] = ".png256",
            [RasterTileFormat.Jpg70] = ".jpg70", [RasterTileFormat.Jpg80] = ".jpg80", [RasterTileFormat.Jpg90] = ".jpg90"
        };

        private static readonly IReadOnlyDictionary<VectorTileFormat, string> VectorFormats = new Dictionary<VectorTileFormat, string>
        {
            [VectorTileFormat.Mvt] = ".mvt", [VectorTileFormat.VectorPbf] = ".vector.pbf"
        };

        // One pool for every service instance; redirects stay off so a request cannot be sent on to another host.
        private static readonly HttpClientHandler NoRedirect = new() { AllowAutoRedirect = false };

        internal static HttpClient CreateClient(HttpMessageHandler handler) =>
            new(handler ?? NoRedirect, disposeHandler: handler != null)
            {
                BaseAddress = new Uri(BaseAddress),
                Timeout = TimeSpan.FromMinutes(1)
            };

        internal static string Profile(RoutingProfile profile) =>
            Profiles.TryGetValue(profile, out var value) ? value : throw new ArgumentOutOfRangeException(nameof(profile), "Unknown Mapbox routing profile.");

        internal static string Endpoint(GeocodingEndpoint endpoint) =>
            GeocodingEndpoints.TryGetValue(endpoint, out var value) ? value : throw new ArgumentOutOfRangeException(nameof(endpoint), "Unknown Mapbox geocoding endpoint.");

        internal static string Format(RasterTileFormat format) =>
            RasterFormats.TryGetValue(format, out var value) ? value : throw new ArgumentOutOfRangeException(nameof(format), "Unknown Mapbox raster tile format.");

        internal static string Format(VectorTileFormat format) =>
            VectorFormats.TryGetValue(format, out var value) ? value : throw new ArgumentOutOfRangeException(nameof(format), "Unknown Mapbox vector tile format.");

        /// <summary>One path segment: caller text escaped so that '/', '?', '#', '%' and dot segments stay inside it.</summary>
        internal static string Segment(string value, string name) =>
            string.IsNullOrEmpty(value) ? throw new ArgumentException($"Mapbox {name} is required.", name) : Uri.EscapeDataString(value);

        internal static string Number(decimal value) => value.ToString(CultureInfo.InvariantCulture);

        internal static string Coordinate(Coordinate coordinate)
        {
            ArgumentNullException.ThrowIfNull(coordinate);
            return Number(coordinate.Longitude) + "," + Number(coordinate.Latitude);
        }

        internal static string Coordinates(IEnumerable<Coordinate> coordinates)
        {
            ArgumentNullException.ThrowIfNull(coordinates);
            return string.Join(";", coordinates.Select(Coordinate));
        }

        /// <summary>The query string: every name and value escaped; null values are left out.</summary>
        internal static string Query(params (string Name, string Value)[] parameters) =>
            "?" + string.Join("&", parameters.Where(parameter => parameter.Value != null)
                .Select(parameter => Uri.EscapeDataString(parameter.Name) + "=" + Uri.EscapeDataString(parameter.Value)));
    }
}
