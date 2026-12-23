using Microsoft.AspNetCore.Http;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// The caller's address recorded by sign-in (refresh-token CreatedByIp, the second sign-in step, revocation). The
    /// forwarded-headers middleware (Startup.CreateForwardedHeadersOptions) has already replaced the connection address with
    /// the client address reported by the edge proxy, so REST, GraphQL and gRPC all read it from the connection and none of
    /// them parses X-Forwarded-For itself.
    /// </summary>
    public static class ClientAddress
    {
        public static string Of(HttpContext context)
        {
            var address = context?.Connection?.RemoteIpAddress;
            if (address == null) return string.Empty;
            return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }
    }
}
