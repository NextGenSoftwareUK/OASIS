using System;
using System.Net.Http;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Enums;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Extensions;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Map;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Requests;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxMaps
{
    public class MapboxMapService : IMapboxMapService
    {
        private readonly string _mapBoxToken;
        private readonly string _baseUrl;

        private readonly HttpClient _httpClient;
        
        public MapboxMapService() : this(MapboxAccessToken.FromEnvironment()) { }

        public MapboxMapService(string accessToken) : this(accessToken, null) { }

        internal MapboxMapService(string accessToken, HttpMessageHandler handler)
        {
            _baseUrl = MapboxUrl.BaseAddress;
            _mapBoxToken = MapboxAccessToken.Normalise(accessToken)
                ?? throw new InvalidOperationException(MapboxAccessToken.MissingMessage("Mapbox Maps API"));
            _httpClient = MapboxUrl.CreateClient(handler);
        }
        
        /// <summary>
        /// Sends get request to Mapbox API for getting tile maps
        /// </summary>
        /// <param name="url">Represents url with required parameters</param>
        /// <returns>Tile Map Bytes</returns>
        private async Task<byte[]> RetrieveBytes(string url)
        {
            var httpRequest = new HttpRequestMessage()
            {
                Method = HttpMethod.Get,
                RequestUri = new Uri(_httpClient.BaseAddress + url)
            };
            var responseMessage = await _httpClient.SendAsync(httpRequest);
            var responseBytes = await responseMessage.Content.ReadAsByteArrayAsync();
            return responseBytes;
        }
        
        /// <summary>
        /// Represents an Mapbox API for getting Vector Tile Map
        /// More Information On: https://docs.mapbox.com/api/maps/vector-tiles/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Vector Tile Bytes</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<VectorTile>> GetVectorTileMap(GetVectorTileRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            var response = new Response<VectorTile>();
            try
            {
                response.Payload.Bytes = await RetrieveBytes($"v4/{MapboxUrl.Segment(request.TilesetId, "tileset id")}/{MapboxUrl.Number(request.Zoom)}/{MapboxUrl.Number(request.X)}/{MapboxUrl.Number(request.Y)}{MapboxUrl.Format(request.Format)}"
                    + MapboxUrl.Query(("access_token", _mapBoxToken)));
                return response;
            }
            catch (Exception e)
            {
                response.StatusCode = ResponseStatusCode.Fail;
                response.Message = e.Message;
                return response;
            }
        }

        /// <summary>
        /// Represents an Mapbox API for getting Raster Tile Map
        /// More Information On: https://docs.mapbox.com/api/maps/raster-tiles/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Raster Tile Bytes</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<RasterTile>> GetRasterTileMap(GetRasterTileRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            var response = new Response<RasterTile>();
            try
            {
                response.Payload.Bytes = await RetrieveBytes($"v4/{MapboxUrl.Segment(request.TilesetId, "tileset id")}/{MapboxUrl.Number(request.Zoom)}/{MapboxUrl.Number(request.X)}/{MapboxUrl.Number(request.Y)}@2x{MapboxUrl.Format(request.Format)}"
                    + MapboxUrl.Query(("access_token", _mapBoxToken)));
                return response;
            }
            catch (Exception e)
            {
                response.StatusCode = ResponseStatusCode.Fail;
                response.Message = e.Message;
                return response;
            }
        }

        /// <summary>
        /// Represents an Mapbox API for getting Static Image Map
        /// More Information On: https://docs.mapbox.com/api/maps/static-images/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Static Image Bytes</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<StaticImage>> GetStaticImageMap(GetStaticImageRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            var response = new Response<StaticImage>();
            try
            {
                response.Payload.Bytes = await RetrieveBytes($"styles/v1/{MapboxUrl.Segment(request.Username, "user name")}/{MapboxUrl.Segment(request.StyleId, "style id")}/static/"
                    + (string.IsNullOrEmpty(request.Overlay) ? "" : MapboxUrl.Segment(request.Overlay, "overlay") + "/")
                    + $"{MapboxUrl.Number(request.Longitude)},{MapboxUrl.Number(request.Latitude)},{MapboxUrl.Number(request.Zoom)},{MapboxUrl.Number(request.Bearing)},{MapboxUrl.Number(request.Pitch)}/{request.Width}x{request.Height}@2x"
                    + MapboxUrl.Query(("access_token", _mapBoxToken)));
                return response;
            }
            catch (Exception e)
            {
                response.StatusCode = ResponseStatusCode.Fail;
                response.Message = e.Message;
                return response;
            }
        }

        /// <summary>
        /// Represents an Mapbox API for getting Static Tile Map
        /// More Information On: https://docs.mapbox.com/api/maps/static-tiles/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Static Tile Bytes</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<StaticTile>> GetStaticTileMap(GetStaticTileRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            var response = new Response<StaticTile>();
            try
            {
                response.Payload.Bytes = await RetrieveBytes($"styles/v1/{MapboxUrl.Segment(request.Username, "user name")}/{MapboxUrl.Segment(request.StyleId, "style id")}/tiles/{MapboxUrl.Number(request.TileSize)}/{MapboxUrl.Number(request.Z)}/{MapboxUrl.Number(request.X)}/{MapboxUrl.Number(request.Y)}@2x"
                    + MapboxUrl.Query(("access_token", _mapBoxToken)));
                return response;
            }
            catch (Exception e)
            {
                response.StatusCode = ResponseStatusCode.Fail;
                response.Message = e.Message;
                return response;
            }        
        }
    }
}