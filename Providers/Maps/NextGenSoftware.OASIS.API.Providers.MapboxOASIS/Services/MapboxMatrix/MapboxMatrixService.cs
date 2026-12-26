using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Enums;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Matrix;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Requests;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxMatrix
{
    public class MapboxMatrixService : IMapboxMatrixService
    {
        private readonly string _mapBoxToken;
        private readonly string _baseUrl;

        private readonly HttpClient _httpClient;
        
        public MapboxMatrixService() : this(MapboxAccessToken.FromEnvironment()) { }

        public MapboxMatrixService(string accessToken) : this(accessToken, null) { }

        internal MapboxMatrixService(string accessToken, HttpMessageHandler handler)
        {
            _baseUrl = MapboxUrl.BaseAddress;
            _mapBoxToken = MapboxAccessToken.Normalise(accessToken)
                ?? throw new InvalidOperationException(MapboxAccessToken.MissingMessage("Mapbox Matrix API"));
            _httpClient = MapboxUrl.CreateClient(handler);
        }
        
        /// <summary>
        /// Represents an Mapbox Matrix
        /// More Information On: https://docs.mapbox.com/api/navigation/matrix/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Built Matrix Response from Mapbox API</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<Matrix>> GetMatrix(GetMatrixRequest request)
        {
            if (request == null)
                throw new ArgumentNullException();
            
            var response = new Response<Matrix>();
            
            try
            {
                var url = $"directions-matrix/v1/{MapboxUrl.Profile(request.RoutingProfile)}/{MapboxUrl.Coordinates(request.Coordinates)}"
                    + MapboxUrl.Query(("access_token", _mapBoxToken));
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
                var entity = JsonConvert.DeserializeObject<Matrix>(responseContent);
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