using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Enums;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Extensions;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Geocoding;
using NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Models.Requests;

namespace NextGenSoftware.OASIS.API.Providers.MapboxOASIS.Services.MapboxGeocoding
{
    public class MapboxGeocodingService : IMapboxGeocodingService
    {
        private readonly string _mapBoxToken;
        private readonly string _baseUrl;

        private readonly HttpClient _httpClient;
        
        public MapboxGeocodingService() : this(MapboxAccessToken.FromEnvironment()) { }

        public MapboxGeocodingService(string accessToken) : this(accessToken, null) { }

        internal MapboxGeocodingService(string accessToken, HttpMessageHandler handler)
        {
            _baseUrl = MapboxUrl.BaseAddress;
            _mapBoxToken = MapboxAccessToken.Normalise(accessToken)
                ?? throw new InvalidOperationException(MapboxAccessToken.MissingMessage("Mapbox Geocoding API"));
            _httpClient = MapboxUrl.CreateClient(handler);
        }
        
        /// <summary>
        /// Represents an Mapbox Geocoding API for Forward Geocoding
        /// More Information On: https://docs.mapbox.com/api/search/geocoding/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Built Forward Geocoding Response from Mapbox API</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<Geocoding>> GetForwardGeocoding(GetForwardGeocodingRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            
            var response = new Response<Geocoding>();
            
            try
            {
                var endpoint = $"geocoding/v5/{MapboxUrl.Endpoint(request.Endpoint)}/{MapboxUrl.Segment(request.SearchText, "search text")}.json"
                    + MapboxUrl.Query(("access_token", _mapBoxToken));
                var requestMessage = new HttpRequestMessage()
                {
                    Method = HttpMethod.Get,
                    RequestUri = new Uri(_httpClient.BaseAddress + endpoint)
                };

                var responseMessage = await _httpClient.SendAsync(requestMessage);
                var responseString = await responseMessage.Content.ReadAsStringAsync();
                if (!responseMessage.IsSuccessStatusCode)
                {
                    response.StatusCode = ResponseStatusCode.Fail;
                    response.Message = responseMessage.ReasonPhrase;
                    return response;
                }
                var entity = JsonConvert.DeserializeObject<Geocoding>(responseString);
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

        /// <summary>
        /// Represents an Mapbox Geocoding API for Reverse Geocoding
        /// More Information On: https://docs.mapbox.com/api/search/geocoding/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Built Reverse Geocoding Response from Mapbox API</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<Geocoding>> GetReverseGeocoding(GetReverseGeocodingRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            
            var response = new Response<Geocoding>();
            
            try
            {
                var endpoint = $"geocoding/v5/{MapboxUrl.Endpoint(request.Endpoint)}/{MapboxUrl.Number(request.Longitude)},{MapboxUrl.Number(request.Latitude)}.json"
                    + MapboxUrl.Query(("access_token", _mapBoxToken));
                var requestMessage = new HttpRequestMessage()
                {
                    Method = HttpMethod.Get,
                    RequestUri = new Uri(_httpClient.BaseAddress + endpoint)
                };

                var responseMessage = await _httpClient.SendAsync(requestMessage);
                var responseString = await responseMessage.Content.ReadAsStringAsync();
                if (!responseMessage.IsSuccessStatusCode)
                {
                    response.StatusCode = ResponseStatusCode.Fail;
                    response.Message = responseMessage.ReasonPhrase;
                    return response;
                }
                var entity = JsonConvert.DeserializeObject<Geocoding>(responseString);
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
        
        /// <summary>
        /// Represents an Mapbox Geocoding API for Batch Reverse Geocoding
        /// More Information On: https://docs.mapbox.com/api/search/geocoding/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Built Batch Reverse Geocoding Response from Mapbox API</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<List<Geocoding>>> GetReverseBatchGeocoding(GetReverseBatchGeocodingRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            
            var response = new Response<List<Geocoding>>();
            
            try
            {
                var endpoint = $"geocoding/v5/{MapboxUrl.Endpoint(request.Endpoint)}/{MapboxUrl.Coordinates(request.Coordinates)}.json"
                    + MapboxUrl.Query(("access_token", _mapBoxToken));
                var requestMessage = new HttpRequestMessage()
                {
                    Method = HttpMethod.Get,
                    RequestUri = new Uri(_httpClient.BaseAddress + endpoint)
                };

                var responseMessage = await _httpClient.SendAsync(requestMessage);
                var responseString = await responseMessage.Content.ReadAsStringAsync();
                if (!responseMessage.IsSuccessStatusCode)
                {
                    response.StatusCode = ResponseStatusCode.Fail;
                    response.Message = responseMessage.ReasonPhrase;
                    return response;
                }
                var entity = JsonConvert.DeserializeObject<List<Geocoding>>(responseString);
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
        
        /// <summary>
        /// Represents an Mapbox Geocoding API for Batch Forward Geocoding
        /// More Information On: https://docs.mapbox.com/api/search/geocoding/
        /// </summary>
        /// <param name="request">URL Parameters</param>
        /// <returns>Built Batch Forward Geocoding Response from Mapbox API</returns>
        /// <exception cref="ArgumentNullException">If request is null</exception>
        public async Task<Response<List<Geocoding>>> GetForwardBatchGeocoding(GetForwardBatchGeocodingRequest request)
        {
            if(request == null)
                throw new ArgumentNullException();
            
            var response = new Response<List<Geocoding>>();
            
            try
            {
                var endpoint = $"geocoding/v5/{MapboxUrl.Endpoint(request.Endpoint)}/{string.Join(";", (request.SearchText ?? throw new ArgumentException("Mapbox search text is required.")).Select(text => MapboxUrl.Segment(text, "search text")))}.json"
                    + MapboxUrl.Query(("access_token", _mapBoxToken));
                var requestMessage = new HttpRequestMessage()
                {
                    Method = HttpMethod.Get,
                    RequestUri = new Uri(_httpClient.BaseAddress + endpoint)
                };

                var responseMessage = await _httpClient.SendAsync(requestMessage);
                var responseString = await responseMessage.Content.ReadAsStringAsync();
                if (!responseMessage.IsSuccessStatusCode)
                {
                    response.StatusCode = ResponseStatusCode.Fail;
                    response.Message = responseMessage.ReasonPhrase;
                    return response;
                }
                var entity = JsonConvert.DeserializeObject<List<Geocoding>>(responseString);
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