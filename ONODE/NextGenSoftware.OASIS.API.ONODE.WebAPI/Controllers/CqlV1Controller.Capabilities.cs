using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

// Separate partial: test projects that link only CqlV1Controller.cs need not compile the certified matrix.
public sealed partial class CqlV1Controller
{
    /// <summary>The certified provider x feature matrix (what each provider evaluates natively; everything else is
    /// refused with a CQL error, never evaluated in memory) merged with this node's live hosted availability.</summary>
    [HttpGet("capabilities")]
    public IActionResult Capabilities()
        => Ok(new NextGenSoftware.OASIS.Common.OASISResult<CqlCapabilityMatrix>(CqlCertifiedCapabilities.Describe(
            HttpContext.RequestServices.GetService<CqlHostedSources>()?.Describe())));
}
