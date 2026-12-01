using System.Threading.Tasks;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>Authenticated searches return real provider results and errors.</summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [EnableCors()]
    public class SearchController : OASISControllerBase
    {
        /// <summary>Searches using the caller's identity and the supplied query.</summary>
        [HttpGet("{searchParams}")]
        [ProducesResponseType(typeof(OASISResult<ISearchResults>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public Task<OASISResult<ISearchResults>> Get(SearchParams searchParams)
            => AuthenticatedSearchExecution.ExecuteAsync(HttpContext, searchParams);

        [HttpGet("{searchParams}/{providerType}/{setGlobally}")]
        public Task<OASISResult<ISearchResults>> Get(SearchParams searchParams,
            ProviderType providerType, bool setGlobally = false)
            => AuthenticatedSearchExecution.ExecuteAsync(HttpContext, searchParams, providerType, setGlobally);

        /// <summary>
        /// Searches with the full JSON query. AvatarId is bound to the signed-in caller.
        /// Recursive selects descendant searching; result child graphs are not eagerly loaded.
        /// Failed or missing provider results remain errors, including when legacy test-data configuration is enabled.
        /// </summary>
        [HttpPost]
        [ProducesResponseType(typeof(OASISResult<ISearchResults>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public Task<OASISResult<ISearchResults>> Search([FromBody] SearchParams searchParams)
            => AuthenticatedSearchExecution.ExecuteAsync(HttpContext, searchParams);
    }
}
