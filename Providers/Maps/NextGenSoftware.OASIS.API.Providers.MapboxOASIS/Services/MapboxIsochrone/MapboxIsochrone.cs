using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Enums;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Isochrone;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Requests;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxIsochrone
{
    public class MapboxIsochrone : IMapboxIsochrone
    {
        private readonly string _mapBoxToken;
        private readonly string _baseUrl;

        private readonly HttpClient _httpClient;
        
        public MapboxIsochrone() : this(MapboxAccessToken.FromEnvironment()) { }

        public MapboxIsochrone(string accessToken) : this(accessToken, null) { }

        internal MapboxIsochrone(string accessToken, HttpMessageHandler handler)
        {
            _baseUrl = MapboxUrl.BaseAddress;
            _mapBoxToken = MapboxAccessToken.Normalise(accessToken)
                ?? throw new InvalidOperationException(MapboxAccessToken.MissingMessage("Mapbox Isochrone API"));
            _httpClient = MapboxUrl.CreateClient(handler);
        }
        
        /// <summary>
        /// Represents an Mapbox Isochrone API
        /// More Information On: https://docs.mapbox.com/api/navigation/isochrone/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Built Isochrone Response from Mapbox API</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<Isochrone>> GetIsochrone(GetIsochroneRequest request)
        {
            if (request == null)
                throw new ArgumentNullException();
            
            var response = new Response<Isochrone>();
            
            try
            {
                var url = $"isochrone/v1/{MapboxUrl.Profile(request.RoutingProfile)}/{MapboxUrl.Coordinate(request.Coordinate)}"
                    + MapboxUrl.Query(("contours_meters", request.ContoursMeters), ("access_token", _mapBoxToken));
                var requestMessage = new HttpRequestMessage()
                {
                    Method = HttpMethod.Get,
                    RequestUri = new Uri(_httpClient.BaseAddress + url)
                };
                var responseMessage = await _httpClient.SendAsync(requestMessage);
                if (!responseMessage.IsSuccessStatusCode)
                {
                    response.StatusCode = ResponseStatusCode.Fail;
                    response.Message = responseMessage.ReasonPhrase;
                    return response;
                }
                var responseContent = await responseMessage.Content.ReadAsStringAsync();
                var entity = JsonConvert.DeserializeObject<Isochrone>(responseContent);
                response.Payload = entity;
                return response;
            }
            catch (Exception e)
            {
                response.Message = e.Message;
                response.StatusCode = ResponseStatusCode.Fail;
                return response;
            }
        }
    }
}